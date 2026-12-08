"""
Low Signal's sound generator. Plain Python 3 (standard library only), so anyone on the team can re-run it.

  python make_sounds.py                      writes the synthesized sounds into ../Synth
  python make_sounds.py --recorded <folder>  also prepares the CC0 recordings (see ../Recorded/CREDITS.md for the
                                             download links) from <folder> into ../Recorded

Synthesized: the robot, its abilities, the HUD and the puzzle machinery (clean electronic tones suit a machine), plus
the seamless ambience beds. Recorded (CC0): bubbles, creature growls and bites, metal impacts, breaking debris, ship
groans and deep rumbles, which are hard to make convincing from scratch.

The folder ends in "~" so Unity ignores it. Sounds are 44.1 kHz mono 16-bit WAV; the game muffles world sounds for
the underwater feel at runtime (GameAudio), so nothing here is pre-filtered for that.
"""
import argparse
import math
import os
import random
import shutil
import struct
import wave

SR = 44100
TAU = 2.0 * math.pi
HERE = os.path.dirname(os.path.abspath(__file__))
SYNTH_DIR = os.path.normpath(os.path.join(HERE, "..", "Synth"))
RECORDED_DIR = os.path.normpath(os.path.join(HERE, "..", "Recorded"))


# ---------------------------------------------------------------- building blocks

def count(seconds):
    return max(1, int(round(seconds * SR)))


def silence(seconds):
    return [0.0] * count(seconds)


def value_at(v, t):
    return v(t) if callable(v) else v


def osc(freq, seconds, shape="sine", amp=1.0, phase=0.0):
    """An oscillator; freq may be a function of time in seconds for glides and vibrato."""
    out = []
    ph = phase
    for i in range(count(seconds)):
        t = i / SR
        p = ph % 1.0
        if shape == "sine":
            s = math.sin(TAU * p)
        elif shape == "tri":
            s = 4.0 * abs(p - 0.5) - 1.0
        elif shape == "saw":
            s = 2.0 * p - 1.0
        elif shape == "square":
            s = 1.0 if p < 0.5 else -1.0
        else:
            raise ValueError(shape)
        out.append(s * value_at(amp, t))
        ph += value_at(freq, t) / SR
    return out


def noise(seconds, colour="white", seed=None):
    rnd = random.Random(seed)
    out = []
    brown = 0.0
    for _ in range(count(seconds)):
        w = rnd.uniform(-1.0, 1.0)
        if colour == "white":
            out.append(w)
        else:
            brown = (brown + 0.02 * w) * 0.998
            out.append(brown * 3.5)
    return out


def biquad(x, kind, cutoff, q=0.707):
    """RBJ biquad; cutoff may be a function of time (coefficients refreshed every 32 samples)."""
    out = [0.0] * len(x)
    x1 = x2 = y1 = y2 = 0.0
    b0 = b1 = b2 = a1 = a2 = 0.0
    for i, s in enumerate(x):
        if i % 32 == 0:
            f = min(max(value_at(cutoff, i / SR), 10.0), SR * 0.45)
            w0 = TAU * f / SR
            cw, sw = math.cos(w0), math.sin(w0)
            alpha = sw / (2.0 * q)
            if kind == "low":
                b0, b1, b2 = (1 - cw) / 2, 1 - cw, (1 - cw) / 2
            elif kind == "high":
                b0, b1, b2 = (1 + cw) / 2, -(1 + cw), (1 + cw) / 2
            else:  # band, constant 0 dB peak
                b0, b1, b2 = alpha, 0.0, -alpha
            a0 = 1 + alpha
            a1, a2 = -2 * cw / a0, (1 - alpha) / a0
            b0, b1, b2 = b0 / a0, b1 / a0, b2 / a0
        y = b0 * s + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1, y2, y1 = x1, s, y1, y
        out[i] = y
    return out


def lowpass(x, cutoff, q=0.707):
    return biquad(x, "low", cutoff, q)


def highpass(x, cutoff, q=0.707):
    return biquad(x, "high", cutoff, q)


def bandpass(x, centre, q=1.0):
    return biquad(x, "band", centre, q)


def env_hit(seconds, attack=0.004, tau=0.1):
    """A quick attack then an exponential decay."""
    out = []
    for i in range(count(seconds)):
        t = i / SR
        a = t / attack if t < attack else math.exp(-(t - attack) / tau)
        out.append(a)
    return out


def env_adsr(seconds, a, d, s, r):
    total = count(seconds)
    out = []
    for i in range(total):
        t = i / SR
        if t < a:
            v = t / a
        elif t < a + d:
            v = 1 - (1 - s) * (t - a) / d
        else:
            v = s
        left = (total - i) / SR
        if left < r:
            v *= left / r
        out.append(v)
    return out


def mul(x, y):
    n = min(len(x), len(y))
    return [x[i] * y[i] for i in range(n)]


def gain(x, g):
    return [s * g for s in x]


def mix(*tracks, at=None):
    """Sums tracks; `at` gives each track's start time in seconds."""
    at = at or [0.0] * len(tracks)
    length = max(count(o) + len(t) for t, o in zip(tracks, at))
    out = [0.0] * length
    for t, o in zip(tracks, at):
        start = int(round(o * SR))
        for i, s in enumerate(t):
            out[start + i] += s
    return out


def pad(x, seconds):
    return x + [0.0] * max(0, count(seconds) - len(x))


def echo(x, delay, feedback, wet, tail=1.0):
    d = count(delay)
    y = x + [0.0] * count(tail)
    buf = [0.0] * len(y)
    for i in range(len(y)):
        delayed = buf[i - d] if i >= d else 0.0
        buf[i] = y[i] + delayed * feedback
        y[i] = y[i] + delayed * wet
    return y


def reverb(x, size=1.0, wet=0.3, tail=1.5, damp=0.3):
    """A small Schroeder reverb: four damped combs into two allpasses."""
    y = x + [0.0] * count(tail)
    combs = [int(d * size) for d in (1557, 1617, 1491, 1422)]
    acc = [0.0] * len(y)
    for d in combs:
        buf = [0.0] * len(y)
        lp = 0.0
        for i in range(len(y)):
            back = buf[i - d] if i >= d else 0.0
            lp = back * (1 - damp) + lp * damp
            buf[i] = y[i] + lp * 0.82
            acc[i] += back
    for d in (225, 556):
        out = [0.0] * len(acc)
        for i in range(len(acc)):
            back = out[i - d] if i >= d else 0.0
            src = acc[i - d] if i >= d else 0.0
            out[i] = -0.5 * acc[i] + src + 0.5 * back
        acc = out
    return [y[i] + acc[i] * wet * 0.25 for i in range(len(y))]


def fade(x, fade_in=0.002, fade_out=0.01):
    n_in, n_out = count(fade_in), count(fade_out)
    y = list(x)
    for i in range(min(n_in, len(y))):
        y[i] *= i / n_in
    for i in range(min(n_out, len(y))):
        y[-1 - i] *= i / n_out
    return y


def loopify(x, crossfade):
    """Blends the tail into the head so the sound repeats without a seam."""
    xf = count(crossfade)
    body = x[: len(x) - xf]
    for i in range(xf):
        w = i / xf
        body[i] = x[i] * w + x[len(x) - xf + i] * (1 - w)
    return body


def normalise(x, peak=0.89):
    top = max(1e-9, max(abs(s) for s in x))
    return [s * peak / top for s in x]


def write(folder, name, x, peak=0.89, loop=False):
    os.makedirs(folder, exist_ok=True)
    x = normalise(x, peak)
    if not loop:
        x = fade(x)
    path = os.path.join(folder, name + ".wav")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1.0, min(1.0, s)) * 32767)) for s in x))
    print("  %-22s %5.2fs" % (name, len(x) / SR))


def bubble(freq, seconds, seed=0):
    """A single bubble: a damped sine whose pitch rises as it rings (the Minnaert resonance)."""
    tau = seconds / 4.0
    return mul(osc(lambda t: freq * (1 + 0.9 * t / seconds), seconds), env_hit(seconds, 0.001, tau))


def blip(freq, seconds, shape="tri", tau=None):
    return mul(osc(freq, seconds, shape), env_hit(seconds, 0.002, tau or seconds / 3))


def crackle(seconds, density, seed=1):
    rnd = random.Random(seed)
    out = [0.0] * count(seconds)
    for i in range(len(out)):
        if rnd.random() < density:
            out[i] = rnd.uniform(-1, 1)
    return out


def glide(f0, f1, seconds, curve="exp"):
    if curve == "exp":
        return lambda t: f0 * (f1 / f0) ** min(1.0, t / seconds)
    return lambda t: f0 + (f1 - f0) * min(1.0, t / seconds)


# ---------------------------------------------------------------- the sounds

def ui_sounds(out):
    click = mix(gain(highpass(noise(0.004, seed=3), 2500), 0.6), blip(2400, 0.03, "sine", 0.008))
    write(out, "ui_click", click, 0.55)
    write(out, "ui_hover", blip(3200, 0.025, "sine", 0.006), 0.3)
    toast = reverb(mix(mix(blip(880, 0.5, "sine", 0.16), gain(blip(1760, 0.3, "sine", 0.08), 0.2)),
                       mix(blip(1318.5, 0.55, "sine", 0.18), gain(blip(2637, 0.3, "sine", 0.08), 0.2)), at=[0, 0.09]),
                   0.6, 0.25, 0.6)
    write(out, "ui_toast", toast, 0.5)
    denied = lowpass(mix(osc(180, 0.08, "square"), osc(180, 0.08, "square"), at=[0, 0.13]), 1400)
    write(out, "ui_denied", denied, 0.5)
    sweep = mul(osc(glide(500, 1100, 0.12), 0.14, "tri"), env_hit(0.14, 0.01, 0.05))
    whoosh = mul(bandpass(noise(0.14, seed=4), glide(900, 2600, 0.14), 1.5), env_hit(0.14, 0.03, 0.05))
    write(out, "wheel_open", mix(sweep, gain(whoosh, 0.5)), 0.45)
    write(out, "wheel_select", blip(1800, 0.02, "tri", 0.006), 0.4)


def ability_sounds(out):
    # SONAR BLAST: the classic ping, gliding down a touch, with echoes off distant rock.
    ping = mix(mul(osc(glide(1500, 1430, 1.2), 1.4), env_hit(1.4, 0.003, 0.32)),
               gain(mul(osc(3000, 0.5), env_hit(0.5, 0.002, 0.08)), 0.15))
    write(out, "sonar_ping", reverb(echo(lowpass(ping, 6000), 0.38, 0.45, 0.5, 1.6), 1.3, 0.35, 1.2), 0.8)

    # SCANNER: used constantly, so it is kept low and soft: a gentle sine swell rising an octave (220 to 440 Hz)
    # with a quiet fifth above and a hush of filtered breath, eased in and out so it has no edge.
    n = 1.0
    chirp = mul(osc(lambda t: glide(220, 440, 0.9)(t) * (1 + 0.004 * math.sin(TAU * 5 * t)), n),
                env_adsr(n, 0.25, 0.35, 0.55, 0.4))
    fifth = gain(mul(osc(glide(330, 660, 0.9), n), env_adsr(n, 0.35, 0.3, 0.4, 0.4)), 0.18)
    breath = gain(mul(lowpass(bandpass(noise(n, seed=5), glide(300, 900, 0.9), 1.2), 1200), env_adsr(n, 0.3, 0.3, 0.4, 0.4)), 0.25)
    write(out, "scan_sweep", lowpass(reverb(mix(chirp, fifth, breath), 0.8, 0.3, 0.7), 2000), 0.5)
    # A found signal: two soft, rounded notes (A5 then E6 was shrill; now A4 then E5).
    write(out, "signal_blip", lowpass(mix(blip(440, 0.12, "sine", 0.05), blip(659.3, 0.16, "sine", 0.06), at=[0, 0.08]), 2500), 0.4)

    # CAMO: detuned voices shimmer up as the robot fades out (and down as it comes back).
    def shimmer(f0, f1, seconds, seed):
        voices = [mul(osc(glide(f0 * d, f1 * d, seconds * 0.9), seconds),
                      [0.6 + 0.4 * math.sin(TAU * 12 * i / SR + seed) for i in range(count(seconds))])
                  for d in (1.0, 1.006, 0.994, 1.5, 2.01)]
        air = gain(bandpass(noise(seconds, seed=seed), 6000, 1.5), 0.5)
        return mul(mix(*voices, air), env_adsr(seconds, 0.05, 0.2, 0.7, seconds * 0.4))
    write(out, "camo_on", reverb(shimmer(300, 900, 0.8, 6), 0.8, 0.35, 0.6), 0.5)
    write(out, "camo_off", reverb(shimmer(900, 300, 0.6, 7), 0.8, 0.3, 0.5), 0.45)

    # BOOST: a jet whoosh with a low kick and a rising whine.
    n = 0.75
    centre = lambda t: 300 + 2200 * math.sin(math.pi * min(1.0, t / 0.5)) ** 0.7
    whoosh = mul(bandpass(noise(n, seed=8), centre, 1.2), env_hit(n, 0.03, 0.22))
    kick = mul(osc(glide(90, 45, 0.15), 0.2), env_hit(0.2, 0.002, 0.05))
    whine = gain(mul(osc(glide(140, 300, 0.5), n, "saw"), env_hit(n, 0.05, 0.2)), 0.15)
    write(out, "boost", mix(whoosh, kick, lowpass(whine, 1500)), 0.8)

    click = gain(highpass(noise(0.003, seed=9), 3000), 0.7)
    on_hum = mul(lowpass(osc(120, 0.18, "saw"), glide(300, 2500, 0.15)), env_hit(0.18, 0.01, 0.06))
    off_hum = mul(lowpass(osc(120, 0.15, "saw"), glide(2500, 200, 0.12)), env_hit(0.15, 0.002, 0.05))
    write(out, "light_on", mix(click, gain(on_hum, 0.5)), 0.4)
    write(out, "light_off", mix(click, gain(off_hum, 0.5)), 0.35)


def story_sounds(out):
    # NEW OBJECTIVE: a bright rising arpeggio (D5, A5, D6) that reads as news, not danger, played twice quickly.
    notes = [(587.3, 0.0), (880.0, 0.07), (1174.7, 0.14)]
    arp = mix(*[gain(blip(f, 0.32, "tri", 0.09), 0.8) for f, _ in notes], at=[t for _, t in notes])
    write(out, "objective_alert", reverb(lowpass(mix(arp, gain(arp, 0.55), at=[0, 0.3]), 4500), 0.6, 0.25, 0.6), 0.55)

    # The internal system's transmission: a squelch of radio static, then two beeps up as it opens (down as it closes).
    def squelch(seed):
        return mul(bandpass(noise(0.16, seed=seed), 1800, 0.8), env_hit(0.16, 0.004, 0.05))
    beeps_up = mix(blip(740, 0.09, "sine", 0.03), blip(988, 0.12, "sine", 0.04), at=[0, 0.1])
    beeps_down = mix(blip(988, 0.09, "sine", 0.03), blip(659.3, 0.14, "sine", 0.05), at=[0, 0.1])
    write(out, "transmission_open", lowpass(mix(gain(squelch(21), 0.6), beeps_up, at=[0, 0.12]), 4000), 0.5)
    write(out, "transmission_close", lowpass(mix(beeps_down, gain(squelch(22), 0.5), at=[0, 0.22]), 4000), 0.45)


def robot_sounds(out):
    alarm = lowpass(mix(osc(lambda t: 880 * (1 + 0.004 * math.sin(TAU * 7 * t)), 0.15, "square"),
                        osc(660, 0.2, "square"), at=[0, 0.17]), 2600)
    write(out, "low_energy_alarm", mul(alarm, env_adsr(0.37, 0.005, 0.05, 0.85, 0.04)), 0.4)

    # SIGNAL LOST: everything winds down, crackles and dies with a thunk.
    n = 2.4
    wind = lowpass(osc(glide(400, 40, 2.2), n, "saw"), glide(3000, 150, 2.2))
    wind = mul(wind, env_adsr(n, 0.01, 0.5, 0.8, 0.9))
    spark = mul(bandpass(crackle(n, 0.004, 10), 3000, 0.8), env_hit(n, 0.01, 0.7))
    thunk = mul(osc(glide(80, 40, 0.2), 0.3), env_hit(0.3, 0.002, 0.08))
    write(out, "power_down", mix(wind, gain(spark, 0.8), thunk, at=[0, 0, 2.05]), 0.75)

    # Swimming: jet wash over a low motor; hovering: a quiet servo hum. Both loop.
    n = 4.5
    wash = lowpass(noise(n, "brown", seed=11), 700)
    hiss = mul(bandpass(noise(n, seed=12), 1200, 0.8), [0.5 + 0.5 * math.sin(TAU * 0.7 * i / SR) for i in range(count(n))])
    motor = mix(osc(75, n), gain(osc(150, n), 0.4), gain(osc(225.5, n), 0.15))
    write(out, "thruster_loop", loopify(mix(wash, gain(hiss, 0.25), gain(motor, 0.35)), 0.5), 0.6, loop=True)
    hum = mix(osc(110, n), gain(osc(220, n), 0.3), gain(osc(330.7, n), 0.1))
    hum = mul(hum, [0.8 + 0.2 * math.sin(TAU * 0.5 * i / SR) for i in range(count(n))])
    write(out, "hover_loop", loopify(mix(hum, gain(lowpass(noise(n, "brown", seed=13), 400), 0.4)), 0.5), 0.35, loop=True)


def creature_sounds(out):
    # The angler's lure: two close tones beating against each other, trembling.
    n = 5.0
    trem = [0.7 + 0.3 * math.sin(TAU * 3 * i / SR) for i in range(count(n))]
    hum = mix(osc(196, n), osc(197.3, n), gain(osc(392, n), 0.2), gain(osc(1568, n), 0.04))
    write(out, "lure_hum", loopify(mul(hum, trem), 0.6), 0.4, loop=True)

    # HUNTED: a dark cluster swells up when something starts to chase.
    n = 2.6
    cluster = lowpass(mix(osc(55, n, "saw"), osc(58.3, n, "saw"), osc(82.4, n, "saw")), glide(300, 1100, 1.4))
    high = gain(mul(osc(1244.5, n), env_adsr(n, 1.2, 0.2, 0.8, 0.9)), 0.06)
    write(out, "hunted_sting", mul(mix(cluster, high), env_adsr(n, 1.1, 0.3, 0.8, 1.0)), 0.7)

    # The plastic-crusted whale's call: a long, low moan that swoops up and sinks away, carried a long way.
    n = 4.6

    def contour(t):
        if t < 1.4:
            return 78 + 72 * math.sin(t / 1.4 * math.pi / 2)
        if t < 3.2:
            return 150 - 45 * (t - 1.4) / 1.8
        return 105 + 14 * math.sin((t - 3.2) / 1.4 * math.pi / 2)

    def voice(k, amp):
        return osc(lambda t: k * contour(t) * (1 + 0.012 * math.sin(TAU * 4.5 * t)), n, "sine", amp)

    moan = mix(voice(1, 1.0), voice(2, 0.45), voice(3, 0.22), voice(4, 0.08))
    moan = mix(lowpass(moan, 900), gain(bandpass(moan, 420, 2.0), 0.5))
    write(out, "whale_call", reverb(mul(moan, env_adsr(n, 0.6, 0.4, 0.85, 1.6)), 1.6, 0.45, 3.0), 0.7)

def chaff_sounds(out):
    # CHAFF landing on fish: not a reward chime but a signal being scrambled. Two detuned saws a semitone apart fall
    # away together through a closing filter, over a dull thump and a fizz of static that thins out, leaving a low
    # tritone grumble to sink into the reverb.
    n = 1.6
    fall = lowpass(mix(osc(glide(220, 46, 1.1), n, "saw"), osc(glide(233, 49, 1.15), n, "saw"),
                       gain(osc(glide(110, 30, 1.2), n, "saw"), 0.6)), glide(2600, 220, 1.0))
    fall = mul(fall, env_adsr(n, 0.01, 0.35, 0.55, 1.0))
    thump = mul(osc(glide(80, 38, 0.3), 0.45), env_hit(0.45, 0.003, 0.12))
    fizz = mul(bandpass(crackle(n, 0.08, seed=61), 2600, 0.8), env_hit(n, 0.002, 0.28))
    grumble = mul(mix(osc(41.2, n, "saw"), gain(osc(58.3, n, "saw"), 0.7)), env_adsr(n, 0.15, 0.3, 0.6, 1.0))
    grumble = lowpass(grumble, 260)
    tone = mix(gain(fall, 0.8), thump, gain(fizz, 0.45), gain(grumble, 0.55))
    write(out, "chaff_scatter", reverb(tone, 1.2, 0.35, 1.2), 0.7)


def shock_sounds(out):
    # A jelly's sting: a hurt, not a reward. A sharp snap, then a ragged, overdriven mains buzz stuttering on and off
    # and sagging in pitch as the charge drains, through a fizz of arcing, cut off dead with only a short tail.
    n = 0.75
    rnd = random.Random(62)
    snap = mul(highpass(noise(0.05, seed=621), 1800), env_hit(0.05, 0.0005, 0.012))
    buzz = mix(osc(glide(118, 62, 0.7), n, "square"), gain(osc(glide(177, 93, 0.7), n, "saw"), 0.6), gain(osc(glide(59, 31, 0.7), n, "square"), 0.5))
    # Stutter: the arc catching and dropping out, faster at first.
    gate, on, left = [], 1.0, 0
    for i in range(count(n)):
        if left <= 0:
            on = 1.0 if rnd.random() < 0.72 else 0.15
            left = int(SR * rnd.uniform(0.008, 0.03 + 0.05 * i / count(n)))
        left -= 1
        gate.append(on)
    gate = lowpass(gate, 400)
    buzz = mul(mul(buzz, gate), env_adsr(n, 0.002, 0.1, 0.75, 0.25))
    buzz = [math.tanh(3.2 * s) for s in lowpass(buzz, 3200)]
    arcs = mul(bandpass(crackle(n, 0.12, seed=622), 4200, 0.7), env_adsr(n, 0.001, 0.15, 0.5, 0.3))
    tone = mix(gain(snap, 0.9), gain(buzz, 0.55), gain(arcs, 0.5))
    write(out, "electric_shock", reverb(tone, 0.5, 0.15, 0.4), 0.85)


def grouper_sounds(out):
    # The goliath grouper's roar: groupers boom with their swim bladder, so a huge, low, throbbing boom with a ragged,
    # gargling throat over it, swelling and sagging away, heard through a lot of water.
    n = 3.4
    rnd = random.Random(71)
    flutter = [0.6 + 0.4 * math.sin(TAU * (11 + 4 * math.sin(TAU * 0.7 * i / SR)) * i / SR) for i in range(count(n))]
    boom = mix(osc(glide(52, 34, n), n, "saw"), gain(osc(glide(78, 47, n), n, "saw"), 0.6), gain(osc(glide(26, 19, n), n), 1.2))
    boom = mul(lowpass(boom, 240), flutter)
    throat = mul(bandpass(noise(n, "brown", seed=72), glide(420, 180, n), 1.4), flutter)
    gargle = mul(bandpass(crackle(n, 0.05, seed=73), 650, 0.8), env_adsr(n, 0.3, 0.5, 0.6, 1.4))
    roar = mix(boom, gain(throat, 0.8), gain(gargle, 0.35))
    roar = [math.tanh(2.4 * s) for s in mul(roar, env_adsr(n, 0.35, 0.6, 0.75, 1.6))]
    write(out, "grouper_roar", reverb(lowpass(roar, 1400), 1.6, 0.4, 2.5), 0.9)

    # The chase pulse: a heartbeat-like double thump under everything while it's after the robot, looped. Its pitch is
    # raised as it closes in, which also quickens it.
    n = 1.2
    def thump(at, level):
        t = count(0.35)
        body = mul(osc(glide(62, 38, 0.35), 0.35), env_hit(0.35, 0.004, 0.09))
        return pad([0.0] * int(at * SR) + gain(body, level), n)
    beat = mix(thump(0.0, 1.0), thump(0.24, 0.7))
    under = gain(mul(lowpass(noise(n, "brown", seed=74), 120), [0.5 + 0.5 * math.sin(TAU * i / count(n)) for i in range(count(n))]), 0.25)
    write(out, "chase_pulse", lowpass(mix(beat, under), 500), 0.8, loop=True)


def scatter_bubbles(seconds, how_many, seed, low=300, high=1500, level=(0.03, 0.12)):
    """Bubbles breaking free: thick at the start and thinning out."""
    rnd = random.Random(seed)
    out = [0.0] * count(seconds)
    for _ in range(how_many):
        when = (rnd.random() ** 1.8) * (seconds - 0.2)
        b = bubble(rnd.uniform(low, high), rnd.uniform(0.03, 0.12))
        g = rnd.uniform(*level) * (1 - when / seconds)
        start = int(when * SR)
        for i, s in enumerate(b):
            if start + i < len(out):
                out[start + i] += s * g
    return out


def crash_sounds(out):
    """The scout ship's crash in the Shallows intro, heard from under the water."""
    # Through the surface: a deep whump and a roar of air dragged down with the hull, breaking up into bubbles.
    n = 3.2
    whump = mul(osc(glide(95, 32, 0.7), n), env_hit(n, 0.006, 0.28))
    roar = mul(lowpass(bandpass(noise(n, seed=31), glide(900, 260, 2.2), 0.7), 1800), env_hit(n, 0.03, 0.75))
    write(out, "ship_splash", reverb(mix(whump, gain(roar, 0.7), scatter_bubbles(n, 160, 32)), 1.3, 0.35, 1.5), 0.8)

    # Into the seabed: a heavy boom as the hull crumples and rings, a grinding plough through the sand with plating
    # tearing loose and clattering, a last thud as the nose buries itself, and the water ringing on after.
    n = 5.5
    rnd = random.Random(33)
    boom = mul(mix(osc(glide(72, 26, 1.2), n), gain(osc(glide(140, 50, 0.6), n), 0.35)), env_hit(n, 0.004, 0.55))
    crunch = mul(lowpass(noise(n, seed=34), glide(2400, 500, 0.5)), env_hit(n, 0.002, 0.12))
    # The hull rings like a struck plate: inharmonic partials, quick to die in the water.
    partials = [(118, 0.9, 1.0), (173, 0.7, 0.7), (261, 0.5, 0.5), (377, 0.35, 0.35), (529, 0.25, 0.25), (811, 0.15, 0.15)]
    ring = mix(*[gain(mul(osc(f, n), env_hit(n, 0.002, tau)), a) for f, tau, a in partials])
    skid = 2.3
    judder = [0.55 + 0.45 * abs(math.sin(TAU * 7.5 * i / SR + 0.6 * math.sin(TAU * 1.3 * i / SR))) for i in range(count(skid))]
    scrape = mul(mul(bandpass(noise(skid, seed=35), 340, 0.9), judder), env_adsr(skid, 0.05, 0.3, 0.7, 1.5))
    groan = mul(lowpass(osc(glide(62, 38, skid), skid, "saw"), 260), env_adsr(skid, 0.1, 0.4, 0.6, 1.2))
    clatter = [0.0] * count(n)
    for _ in range(14):
        f = rnd.uniform(500, 1400)
        clink = gain(mul(mix(osc(f, 0.25), gain(osc(f * 2.37, 0.25), 0.4)), env_hit(0.25, 0.001, 0.04)), rnd.uniform(0.08, 0.2))
        start = int(rnd.uniform(0.25, 2.6) * SR)
        for i, s in enumerate(clink):
            clatter[start + i] += s
    thud = mul(mix(osc(glide(60, 30, 0.4), 0.8), gain(lowpass(noise(0.8, seed=36), 400), 0.5)), env_hit(0.8, 0.004, 0.2))
    crash = mix(boom, gain(crunch, 0.6), gain(ring, 0.35), gain(scrape, 0.5), gain(groan, 0.4), clatter, gain(thud, 0.6),
                gain(scatter_bubbles(3.0, 120, 37), 0.6), at=[0, 0, 0, 0.1, 0.1, 0, 2.15, 0.05])
    write(out, "ship_crash", reverb(lowpass(crash, 3000), 1.5, 0.4, 2.0), 0.9)


def objective_sounds(out):
    n = 2.0
    chatter = [0.0] * count(n)
    rnd = random.Random(14)
    t = 0.0
    while t < n - 0.05:
        b = blip(rnd.choice((880, 1046.5, 1318.5, 1568, 1760, 2093)), 0.025, "square", 0.01)
        for i, s in enumerate(lowpass(b, 4000)):
            chatter[int(t * SR) + i] += s
        t += rnd.uniform(0.04, 0.07)
    write(out, "download_loop", loopify(chatter, 0.05), 0.35, loop=True)
    arp = mix(*[mix(blip(f, 0.35, "sine", 0.12), gain(blip(f * 2, 0.2, "tri", 0.05), 0.2)) for f in (1046.5, 1318.5, 1568, 2093)],
              at=[0, 0.07, 0.14, 0.21])
    write(out, "download_done", reverb(arp, 0.7, 0.3, 0.7), 0.5)
    frag = mix(chatter[: count(0.25)], reverb(mix(blip(1318.5, 0.4, "sine", 0.14), blip(1975.5, 0.5, "sine", 0.18), at=[0, 0.09]), 0.7, 0.3, 0.6),
               at=[0, 0.22])
    write(out, "fragment_found", frag, 0.5)
    write(out, "pickup", mix(mul(osc(glide(600, 1250, 0.1), 0.14, "tri"), env_hit(0.14, 0.004, 0.05)), gain(blip(2500, 0.05, "sine"), 0.3), at=[0, 0.06]), 0.45)
    write(out, "place", mul(osc(glide(900, 480, 0.12), 0.15, "tri"), env_hit(0.15, 0.004, 0.05)), 0.4)
    chord = mix(*[mul(osc(f, 1.6), env_hit(1.6, 0.03, 0.55)) for f in (523.25, 659.25, 783.99, 1046.5)], at=[0, 0.08, 0.16, 0.3])
    swell = gain(mul(osc(261.6, 1.8), env_adsr(1.8, 0.4, 0.3, 0.5, 0.8)), 0.4)
    write(out, "checkpoint", reverb(mix(chord, swell), 1.0, 0.4, 1.0), 0.5)


def machinery_sounds(out):
    write(out, "keypad_beep", mix(blip(1200, 0.07, "sine", 0.03), gain(blip(2400, 0.04, "tri", 0.01), 0.2)), 0.4)
    granted = lowpass(mix(osc(880, 0.12, "square"), osc(1318.5, 0.2, "square"), at=[0, 0.12]), 3500)
    write(out, "access_granted", reverb(mul(granted, env_adsr(0.32, 0.004, 0.05, 0.8, 0.06)), 0.6, 0.25, 0.4), 0.45)
    denied = lowpass(mix(osc(160, 0.15, "square"), osc(150, 0.22, "square"), at=[0, 0.2]), 1200)
    write(out, "access_denied", denied, 0.5)

    # Light boxes: an electrical charge loop (raised in pitch as it fills), a ping when full, a fizzle on a reset.
    n = 2.0
    buzz = lowpass(osc(120, n, "saw"), 900)
    whine = mul(osc(lambda t: 2400 * (1 + 0.003 * math.sin(TAU * 9 * t)), n), [0.5 + 0.5 * math.sin(TAU * 4 * i / SR) for i in range(count(n))])
    write(out, "light_box_charge", loopify(mix(gain(buzz, 0.6), gain(whine, 0.15)), 0.2), 0.4, loop=True)
    relay = mul(osc(glide(110, 70, 0.08), 0.1), env_hit(0.1, 0.001, 0.025))
    write(out, "light_box_done", reverb(mix(relay, blip(1568, 0.9, "sine", 0.25), gain(blip(2093, 0.8, "sine", 0.2), 0.6), at=[0, 0.02, 0.02]), 0.8, 0.3, 0.8), 0.5)
    fizz = mul(bandpass(crackle(0.9, 0.03, 15), 3000, 0.7), env_hit(0.9, 0.005, 0.25))
    drop = mul(lowpass(osc(glide(300, 70, 0.6), 0.7, "saw"), 1500), env_hit(0.7, 0.005, 0.2))
    write(out, "puzzle_reset", mix(fizz, gain(drop, 0.7)), 0.6)

    # A hatch or locker servo grinding open, ending on a clunk.
    n = 1.3
    servo = lowpass(osc(lambda t: glide(220, 330, 1.0)(t) * (1 + 0.02 * math.sin(TAU * 11 * t)), n, "saw"), 1500)
    servo = mul(servo, env_adsr(n, 0.08, 0.2, 0.7, 0.15))
    clunk = mix(mul(osc(glide(90, 50, 0.15), 0.3), env_hit(0.3, 0.002, 0.06)), gain(mul(lowpass(noise(0.1, seed=16), 1800), env_hit(0.1, 0.001, 0.02)), 0.6))
    write(out, "door_servo", mix(gain(servo, 0.6), gain(lowpass(noise(n, seed=17), 900), 0.1), clunk, at=[0, 0, 1.2]), 0.7)

    n = 2.0
    hum = mix(osc(100, n), gain(osc(200, n), 0.5), gain(osc(300, n), 0.2))
    pulse = mul(osc(1000, n), [max(0.0, math.sin(TAU * 8 * i / SR)) ** 3 for i in range(count(n))])
    write(out, "recharge_loop", loopify(mix(hum, gain(pulse, 0.15)), 0.2), 0.4, loop=True)
    write(out, "recharge_done", reverb(mix(*[blip(f, 0.4, "sine", 0.14) for f in (659.25, 880, 1318.5)], at=[0, 0.08, 0.16]), 0.7, 0.3, 0.6), 0.5)


def ambience_beds(out):
    """Seamless beds: dark water noise, a low drone and synthesized bubbles; the recordings add one-shots on top."""
    def bed(seconds, cutoff, drones, bubbles, seed, moans=0):
        rnd = random.Random(seed)
        water = lowpass(noise(seconds, "brown", seed=seed), cutoff)
        swell = [0.75 + 0.15 * math.sin(TAU * 0.07 * i / SR) + 0.1 * math.sin(TAU * 0.13 * i / SR + 1) for i in range(count(seconds))]
        layers = [mul(water, swell)]
        for f, g in drones:
            layers.append(gain(osc(f, seconds), g))
        fizz = [0.0] * count(seconds)
        for _ in range(bubbles):
            b = bubble(rnd.uniform(350, 1400), rnd.uniform(0.03, 0.09))
            start = rnd.randrange(0, len(fizz) - len(b))
            g = rnd.uniform(0.02, 0.08)
            for i, s in enumerate(b):
                fizz[start + i] += s * g
        layers.append(fizz)
        for k in range(moans):
            m = mul(lowpass(osc(glide(rnd.uniform(160, 200), rnd.uniform(120, 140), 3.0), 3.5, "saw"), 500), env_adsr(3.5, 1.2, 0.5, 0.6, 1.5))
            start = rnd.randrange(count(2), count(seconds - 6))
            for i, s in enumerate(m):
                fizz[start + i] += s * 0.05
        return loopify(mix(*layers), 2.0)
    write(out, "amb_water", bed(22.0, 380, [(41.2, 0.06)], 70, 21), 0.5, loop=True)
    write(out, "amb_deep", bed(24.0, 220, [(32.7, 0.08), (49.0, 0.04)], 25, 22, moans=2), 0.5, loop=True)
    write(out, "amb_city", bed(24.0, 260, [(36.7, 0.07), (36.9, 0.07), (55.0, 0.03)], 15, 23, moans=1), 0.5, loop=True)


# ---------------------------------------------------------------- CC0 recordings

# (source file in the download folder, name in Recorded/, peak level, make it loop?)
RECORDINGS = [
    ("bubbles-loop1-amp.wav", "bubbles_loop_1", 0.6, True),
    ("bubbles-loop2-amp.wav", "bubbles_loop_2", 0.6, True),
    ("bubbles-single1.wav", "bubbles_1", 0.7, False),
    ("bubbles-single2.wav", "bubbles_2", 0.7, False),
    ("bubbles-single3.wav", "bubbles_3", 0.7, False),
    ("eating.wav", "fish_bite", 0.9, False),
    ("thud2.wav", "metal_hit_1", 0.8, False),
    ("thud3.wav", "metal_hit_2", 0.8, False),
    ("clink1_0.wav", "metal_hit_3", 0.6, False),
    ("bong1.wav", "metal_clang_1", 0.7, False),
    ("bing1.wav", "metal_clang_2", 0.6, False),
    ("ambience-1.wav", "dark_sting_1", 0.6, False),
    ("ambience-2.wav", "dark_sting_2", 0.6, False),
    ("ambience-3.wav", "dark_sting_3", 0.6, False),
    ("ambience-4.wav", "dark_sting_4", 0.6, False),
    ("ambience-5.wav", "dark_sting_5", 0.6, False),
]
# Ogg Vorbis files can't be decoded with the standard library, so they're copied as they are.
OGG_COPIES = [
    ("deep_rumble.ogg", "amb_rumble"),
    ("underwater_or_space_engine_0.ogg", "engine_room_rumble"),
    ("ship_destroyed.ogg", "wreck_groan"),
    ("monster.1.ogg", "fish_growl_1"), ("monster.3.ogg", "fish_growl_2"), ("monster.5.ogg", "fish_growl_3"),
    ("monster.8.ogg", "fish_growl_4"), ("monster.11.ogg", "fish_growl_5"), ("monster.14.ogg", "fish_growl_6"),
    ("bfh1_breaking_01.ogg", "wall_break_1"), ("bfh1_breaking_02.ogg", "wall_break_2"), ("bfh1_breaking_03.ogg", "wall_break_3"),
    ("bfh1_metal_falling_01.ogg", "debris_1"), ("bfh1_metal_falling_02.ogg", "debris_2"), ("bfh1_metal_falling_03.ogg", "debris_3"),
    ("bfh1_metal_hit_01.ogg", "metal_hit_4"), ("bfh1_metal_hit_03.ogg", "metal_hit_5"), ("bfh1_metal_hit_05.ogg", "metal_hit_6"),
    ("bfh1_glass_breaking_01.ogg", "glass_break_1"), ("bfh1_glass_breaking_03.ogg", "glass_break_2"),
]


def read_wav_mono(path):
    with wave.open(path, "rb") as w:
        ch, width, rate, frames = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
        raw = w.readframes(frames)
    if rate != SR:
        raise ValueError("%s is %d Hz; expected %d" % (path, rate, SR))
    step = ch * width
    out = []
    for i in range(0, len(raw) - step + 1, step):
        total = 0.0
        for c in range(ch):
            b = raw[i + c * width: i + (c + 1) * width]
            if width == 2:
                total += struct.unpack("<h", b)[0] / 32768.0
            elif width == 3:
                total += int.from_bytes(b, "little", signed=True) / 8388608.0
            else:
                raise ValueError("unsupported sample width")
        out.append(total / ch)
    return out


def find(folder, name):
    for root, _, files in os.walk(folder):
        if name in files:
            return os.path.join(root, name)
    raise FileNotFoundError(name)


def prepare_recordings(source):
    print("Recordings ->", RECORDED_DIR)
    for src, name, peak, loop in RECORDINGS:
        x = read_wav_mono(find(source, src))
        # Trim leading silence so one-shots start on the sound.
        start = next((i for i, s in enumerate(x) if abs(s) > 0.01), 0)
        x = x[max(0, start - 50):]
        write(RECORDED_DIR, name, loopify(x, 0.25) if loop else x, peak, loop)
    for src, name in OGG_COPIES:
        shutil.copyfile(find(source, src), os.path.join(RECORDED_DIR, name + ".ogg"))
        print("  %-22s (copied)" % name)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--recorded", help="folder holding the downloaded CC0 files (zips extracted)")
    args = parser.parse_args()
    print("Synthesized ->", SYNTH_DIR)
    for make in (ui_sounds, ability_sounds, story_sounds, robot_sounds, creature_sounds, chaff_sounds, shock_sounds, grouper_sounds, crash_sounds, objective_sounds, machinery_sounds,
                 ambience_beds):
        make(SYNTH_DIR)
    if args.recorded:
        prepare_recordings(args.recorded)


if __name__ == "__main__":
    main()
