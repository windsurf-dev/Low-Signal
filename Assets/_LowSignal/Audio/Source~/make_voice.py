"""
The robot's internal-system transmissions (MissionBriefing), voiced with Windows' built-in text-to-speech and treated
to sound like they come through the robot's own small speaker:
  mission_briefing     after the Shallows crash (MissionBriefing.AfterCrash)
  freighter_briefing   level 2, on reaching the wreck (FreighterObjectives)
  city_briefing        level 2, leaving the wreck for the Underwater City (ExitCutscene)

  python make_voice.py [name ...]    writes ../Voice/<name>.wav (all of them by default) and prints each line's start time

Windows only (it drives System.Speech through PowerShell); everything else is the standard library and the DSP in
make_sounds.py. When the lines change, paste the printed lines, start times and length into that transmission's
defaults in C# (named above), so the subtitles stay in step with the voice.
"""
import math
import os
import random
import subprocess
import sys
import tempfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from make_sounds import (SR, TAU, bandpass, count, crackle, fade, gain, highpass, lowpass, mix, noise,
                         read_wav_mono, write)

HERE = os.path.dirname(os.path.abspath(__file__))
VOICE_DIR = os.path.normpath(os.path.join(HERE, "..", "Voice"))
VOICE = "Microsoft Zira Desktop"
RATE = -1          # System.Speech rate, -10 to 10: a little slower than normal, calm and deliberate.
LEAD_IN = 0.35     # Seconds of static before the first line.
GAP = 0.5          # Seconds between lines.
TAIL = 0.45        # Seconds of static after the last line.

# name: (lines, seed for the static under them)
TRANSMISSIONS = {
    "mission_briefing": ([
        "Internal system online.",
        "Scout vessel lost. Surface uplink: no carrier.",
        "Mission parameters unchanged.",
        "Your objective is to find the artifact, far below.",
        "Hydroelectric generators installed. Watch your energy. If it runs out, so do you.",
        "Humanity has faith in you.",
    ], 11),
    "freighter_briefing": ([
        "Wreck detected. Scanning.",
        "A data entry is signalling from the captain's deck.",
        "The deck is sealed behind a door with a coded lock.",
        "The code is split in two, somewhere aboard. Start with the cargo hold.",
        "The hull is cracked in places. BOOST can break through.",
    ], 12),
    "city_briefing": ([
        "Data entry secured.",
        "Additional data entries detected.",
        "Sonar contact. Structures, close by: an underwater city.",
        "Head for it.",
    ], 13),
}

SPEAK = r"""
Add-Type -AssemblyName System.Speech
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$s.SelectVoice($env:LS_VOICE)
$s.Rate = [int]$env:LS_RATE
$f = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(44100, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
$s.SetOutputToWaveFile($env:LS_OUT, $f)
$s.Speak($env:LS_TEXT)
$s.Dispose()
"""


def speak(text, path):
    env = dict(os.environ, LS_VOICE=VOICE, LS_RATE=str(RATE), LS_OUT=path, LS_TEXT=text)
    subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", SPEAK], env=env, check=True)
    x = read_wav_mono(path)
    # Trim the synthesizer's own silence so the gaps between lines are ours.
    on = [i for i, s in enumerate(x) if abs(s) > 0.004]
    return x[max(0, on[0] - 200): on[-1] + 400] if on else x


def through_speaker(x):
    """A small, slightly digital speaker: metallic ring, a short chassis comb, telephone band, crushed, warm clip."""
    ring = [s * math.sin(TAU * 90 * i / SR) for i, s in enumerate(x)]
    y = mix(gain(x, 0.85), gain(ring, 0.3))
    d = int(0.006 * SR)
    y = [s + (0.3 * y[i - d] if i >= d else 0.0) for i, s in enumerate(y)]
    y = lowpass(highpass(y, 280, 0.8), 3600, 0.9)
    held, step, levels = 0.0, 3, 512.0
    crushed = []
    for i, s in enumerate(y):
        if i % step == 0:
            held = round(s * levels) / levels
        crushed.append(held)
    y = lowpass(crushed, 5000)
    top = max(1e-9, max(abs(s) for s in y))
    return [math.tanh(1.8 * s / top) / math.tanh(1.8) for s in y]


def static(seconds, seed):
    hiss = gain(bandpass(noise(seconds, seed=seed), 2200, 0.7), 0.035)
    pops = gain(lowpass(crackle(seconds, 0.0005, seed=seed + 1), 3000), 0.2)
    return mix(hiss, pops)


def make(name, lines, seed):
    voiced, starts = [], []
    with tempfile.TemporaryDirectory() as tmp:
        for i, line in enumerate(lines):
            voiced.append(through_speaker(speak(line, os.path.join(tmp, "line%d.wav" % i))))
    t = LEAD_IN
    for v in voiced:
        starts.append(t)
        t += len(v) / SR + GAP
    total = t - GAP + TAIL
    out = [0.0] * count(total)
    for v, start in zip(voiced, starts):
        at = int(start * SR)
        for i, s in enumerate(v):
            out[at + i] += s
    out = mix(gain(out, 0.9), static(total, seed))
    write(VOICE_DIR, name, fade(out, 0.15, 0.3), 0.89)
    print("\nLines and start times (seconds), for %s:" % name)
    for line, start in zip(lines, starts):
        print('    %5.2f  "%s"' % (start, line))
    print("  length %.2f s" % total)
    print("\nC#:")
    print("    lines = { " + ", ".join('"%s"' % l for l in lines) + " }")
    print("    starts = { " + ", ".join("%.2ff" % s for s in starts) + " }")
    print("    length = %.2ff" % total)


def main():
    for name in sys.argv[1:] or list(TRANSMISSIONS):
        lines, seed = TRANSMISSIONS[name]
        make(name, lines, seed)


if __name__ == "__main__":
    main()
