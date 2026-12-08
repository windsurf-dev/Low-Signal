using UnityEngine;

/// <summary>
/// The goliath grouper followed the robot down out of the Shallows. On the way down the shipwreck level's winding
/// entrance cave, the robot hears it first, far behind and closing; past the last side passage it smashes into the
/// passage behind the robot and hunts it down the last stretch to the cave mouth, which it is too big to fit through.
///
/// Fair: it never comes from ahead, the cave mouth is marked the whole way, it's slower than the robot swimming (only
/// faster than hovering), its rushes are telegraphed by a roar and its lunges by a wind-up with its jaw wide open, it
/// backs off after each bite, a bite throws the robot forward down the passage rather than back, and bites never take
/// the robot's last energy. It eases off if the robot's battery runs low. Scary: a heartbeat-like pulse that quickens
/// as it closes in, the camera shaking with it, its rumble following it down the dark passage, its eyes burning.
///
/// Moves along `route` (the passage's centre line: its children, in order). Escaping sets a LevelProgress flag so it
/// never happens again in that save; dying reloads the last save and it hunts again.
/// </summary>
[DefaultExecutionOrder(100)]
public class GrouperCaveChase : MonoBehaviour
{
    private enum Phase { Waiting, Bursting, Chasing, WindUp, Lunge, Recover, Jammed, Done }

    public const string EscapedFlag = "Grouper chase escaped";

    [Tooltip("The passage's centre line: its children, in order, from the top of the cave to its mouth.")]
    [SerializeField] private Transform route;
    [Tooltip("The fish (a GoliathGrouper), kept hidden until it bursts in.")]
    [SerializeField] private GoliathGrouper grouper;

    [Header("Where, in metres down the passage")]
    [SerializeField] private float firstGrowlAt = 40f;
    [SerializeField] private float secondGrowlAt = 140f;
    [Tooltip("It bursts in once the robot is this far down, just past the second side passage.")]
    [SerializeField] private float chaseStartsAt = 225f;
    [Tooltip("It appears this far behind the robot.")]
    [SerializeField] private float appearBehind = 34f;
    [Tooltip("The robot has escaped once it's this close to the cave mouth; the fish jams a little behind it.")]
    [SerializeField] private float escapeBeforeEnd = 18f;

    [Header("Speeds, in metres a second (the robot hovers at 4.5 and swims at 12)")]
    [SerializeField] private float cruiseSpeed = 6.6f;
    [Tooltip("When it has fallen this far behind, it closes in fast, so it never drops out of sight.")]
    [SerializeField] private float catchUpGap = 30f;
    [SerializeField] private float catchUpSpeed = 10.5f;
    [Tooltip("Every so often it rushes, after a roar.")]
    [SerializeField] private float rushSpeed = 10.8f;
    [SerializeField] private Vector2 rushEvery = new Vector2(6f, 9f);
    [SerializeField] private float rushWarning = 1.1f, rushSeconds = 2.4f;

    [Header("Bites")]
    [SerializeField] private float lungeRange = 8.5f;
    [SerializeField] private float windUpSeconds = 0.85f, lungeSeconds = 0.45f, lungeSpeed = 21f, biteRadius = 3.4f;
    [SerializeField] private float recoverSeconds = 2.4f, lungeCooldown = 3.5f;
    [SerializeField] private float biteEnergy = 15f;
    [Tooltip("A bite never takes the robot below this much energy.")]
    [SerializeField] private float keepEnergy = 10f;
    [SerializeField] private float knockForward = 13f;
    [Tooltip("While it hunts, the robot's jets run on emergency power: swimming costs this much less energy a second (the robot spends 5).")]
    [SerializeField] private float swimRefund = 5f;
    [Tooltip("Metres from the passage's centre line past which the robot is up a side passage: it waits at the mouth instead of going in.")]
    [SerializeField] private float sidePassage = 12f;

    private Vector3[] points;
    private float[] along;
    private float total;

    private UnderwaterSwimController robot;
    private Rigidbody robotBody;
    private PlayerEnergy energy;
    private PowerFailure power;
    private Transform exitMark;
    private int robotIndex = -1;
    private float robotAt, robotOff;

    private Phase phase = Phase.Waiting;
    private int warnings;
    private float at, speed, phaseTime, cooldown, rushIn, rushLeft, shake, closeness;
    private bool rushWarned;
    private Vector3 smoothForward;
    private SoundLoop pulse, rumble;

    private void Awake()
    {
        if (route == null || route.childCount < 2 || grouper == null)
        {
            Debug.LogWarning("Grouper cave chase needs its route and its fish.", this);
            enabled = false;
            return;
        }
        points = new Vector3[route.childCount];
        along = new float[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = route.GetChild(i).position;
            if (i > 0) along[i] = along[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        }
        total = along[points.Length - 1];
        grouper.gameObject.SetActive(false);
        exitMark = new GameObject("Cave mouth (chase exit)").transform;
        exitMark.SetParent(transform, false);
        exitMark.position = points[points.Length - 1];
    }

    private void Start()
    {
        var progress = LevelProgress.For(this);
        progress.Restored += CheckDone;
        CheckDone();
        Debug.Log(phase == Phase.Done ? "Grouper chase: already escaped in this save, so it won't run."
            : "Grouper chase: armed. Growls at " + firstGrowlAt + " m and " + secondGrowlAt + " m, bursts in at " + chaseStartsAt + " m, of " + Mathf.RoundToInt(total) + " m of cave.", this);
    }

    private void CheckDone()
    {
        if (!LevelProgress.For(this).Has(EscapedFlag)) return;
        phase = Phase.Done;
        Stop();
    }

    private void OnDisable() => Stop();

    private void Stop()
    {
        pulse?.Stop(1.5f);
        rumble?.Stop(1.5f);
        pulse = rumble = null;
        if (exitMark != null) WorldMarkerLayer.Clear(exitMark);
        if (grouper != null && phase == Phase.Done) grouper.gameObject.SetActive(false);
    }

    // ---------- The passage ----------

    private Vector3 PointAt(float distance)
    {
        distance = Mathf.Clamp(distance, 0f, total);
        int low = 0, high = along.Length - 1;
        while (high - low > 1)
        {
            int mid = (low + high) / 2;
            if (along[mid] <= distance) low = mid;
            else high = mid;
        }
        float span = along[high] - along[low];
        return Vector3.Lerp(points[low], points[high], span > 1e-5f ? (distance - along[low]) / span : 0f);
    }

    private Vector3 DirectionAt(float distance)
    {
        Vector3 d = PointAt(distance + 2f) - PointAt(distance - 2f);
        return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
    }

    /// <summary>How far down the passage the robot is: the nearest point near where it was last (anywhere, the first time).</summary>
    private void TrackRobot()
    {
        Vector3 p = robotBody != null ? robotBody.position : robot.transform.position;
        // Before the hunt, look along the whole passage (the robot may have come back in from anywhere).
        bool all = robotIndex < 0 || phase == Phase.Waiting;
        int from = all ? 0 : Mathf.Max(0, robotIndex - 80), to = all ? points.Length - 1 : Mathf.Min(points.Length - 1, robotIndex + 80);
        float best = float.MaxValue;
        for (int i = from; i <= to; i++)
        {
            float d = (points[i] - p).sqrMagnitude;
            if (d < best) { best = d; robotIndex = i; }
        }
        robotAt = along[robotIndex];
        robotOff = Mathf.Sqrt(best);
    }

    private bool FindRobot()
    {
        if (robot != null) return true;
        robot = FindFirstObjectByType<UnderwaterSwimController>();
        if (robot == null) return false;
        robotBody = robot.GetComponent<Rigidbody>();
        energy = robot.GetComponent<PlayerEnergy>();
        power = robot.GetComponent<PowerFailure>();
        return true;
    }

    // ---------- The hunt ----------

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || phase == Phase.Done || !FindRobot()) return;
        if (power != null && power.IsDead)
        {
            // Caught out: hold still while the area reloads.
            pulse?.Stop(0.5f);
            rumble?.Stop(0.5f);
            pulse = rumble = null;
            return;
        }
        TrackRobot();
        phaseTime += dt;

        if (phase == Phase.Waiting)
        {
            Stalk();
            return;
        }
        if (phase == Phase.Bursting)
        {
            // A moment of rocks crashing down behind before it shows itself.
            if (phaseTime >= 1.1f) Appear();
            return;
        }
        if (phase != Phase.Jammed && robotAt >= total - escapeBeforeEnd)
        {
            Enter(Phase.Jammed);
            Debug.Log("Grouper chase: the robot escaped; the grouper jams at the cave mouth.", this);
            GameAudio.PlayUI(SoundId.GrouperRoar, 1f, 0.9f);
            HudToast.Show("CONTACT", "IT CAN'T FOLLOW", "Too big for the cave mouth", new Color(0.4f, 1f, 0.75f), 3f, null, SoundId.None);
            LevelProgress.For(this).Set(EscapedFlag);
            WorldMarkerLayer.Clear(exitMark);
        }

        Hunt(dt);
        Place(dt);
        Sound(dt);
    }

    /// <summary>On the way down, before it shows: a growl far behind, then its roar, closer.</summary>
    private void Stalk()
    {
        // Only in the passage itself: the basin outside lies under parts of it, through the rock.
        if (robotOff > 10f) return;
        if (robotAt >= chaseStartsAt)
        {
            if (robotAt >= total - escapeBeforeEnd)
            {
                // Loaded past the cave: nothing left to chase.
                phase = Phase.Done;
                return;
            }
            Enter(Phase.Bursting);
            Debug.Log("Grouper chase: it bursts in behind the robot (" + Mathf.RoundToInt(robotAt) + " m down the cave).", this);
            Vector3 behind = PointAt(robotAt - appearBehind);
            GameAudio.Play(SoundId.WallBreak, behind, 1f, 0.6f);
            GameAudio.Play(SoundId.Debris, behind, 1f, 0.7f);
            shake = Mathf.Max(shake, 1f);
            return;
        }
        if (warnings == 0 && robotAt >= firstGrowlAt)
        {
            warnings = 1;
            Debug.Log("Grouper chase: first growl (" + Mathf.RoundToInt(robotAt) + " m down the cave).", this);
            // Loaded further down already: the earlier warnings have been and gone.
            if (robotAt >= secondGrowlAt) { warnings = 2; return; }
            GameAudio.Play(SoundId.FishGrowl, robot.transform.position - DirectionAt(robotAt) * 40f + Vector3.up * 4f, 1f, 0.45f);
            GameAudio.Play(SoundId.Debris, robot.transform.position - DirectionAt(robotAt) * 30f, 0.5f, 0.5f);
            shake = Mathf.Max(shake, 0.35f);
            HudToast.Show("SONAR", "UNKNOWN CONTACT", "Large. Somewhere behind you.", new Color(1f, 0.75f, 0.25f), 3f);
        }
        else if (warnings == 1 && robotAt >= secondGrowlAt)
        {
            warnings = 2;
            Debug.Log("Grouper chase: second warning (" + Mathf.RoundToInt(robotAt) + " m down the cave).", this);
            GameAudio.PlayUI(SoundId.GrouperRoar, 0.45f, 1.05f);
            shake = Mathf.Max(shake, 0.6f);
            HudToast.Show("SONAR", "CONTACT CLOSING", "It's following you down", new Color(1f, 0.55f, 0.2f), 3f);
        }
    }

    private void Appear()
    {
        at = Mathf.Max(0f, robotAt - appearBehind);
        speed = catchUpSpeed;
        smoothForward = DirectionAt(at);
        grouper.gameObject.SetActive(true);
        Enter(Phase.Chasing);
        cooldown = 1.5f;
        rushIn = Random.Range(rushEvery.x, rushEvery.y) + 2f;
        Place(0f);
        GameAudio.PlayUI(SoundId.GrouperRoar, 1f, 1f);
        GameAudio.PlayUI(SoundId.HuntedSting, 0.9f);
        GameAudio.Play(SoundId.WallBreak, grouper.MouthPoint, 1f, 0.5f);
        shake = 1.4f;
        HudToast.Show("WARNING", "IT FOLLOWED YOU IN", "Emergency power: hold " + robot.ModeKeyName + " and swim for the cave mouth", new Color(1f, 0.25f, 0.2f), 4f, null, SoundId.None);
        WorldMarkerLayer.Mark(exitMark, Vector3.zero, new Color(0.4f, 1f, 0.75f), 600f, "CAVE MOUTH");
        pulse = GameAudio.Loop(SoundId.ChasePulse, null, 0.6f);
        rumble = GameAudio.Loop(SoundId.AmbRumble, grouper.transform, 0.9f);
    }

    private void Enter(Phase next)
    {
        phase = next;
        phaseTime = 0f;
    }

    private void Hunt(float dt)
    {
        float gap = robotAt - at;
        float rage = 0.6f, gape = 0.15f, thrash = 0f, want = cruiseSpeed;
        cooldown -= dt;
        // Emergency power while it hunts: swimming away doesn't drain the battery.
        if (phase != Phase.Jammed && energy != null && robot.IsSwimming && !robot.OnAutopilot) energy.Restore(swimRefund * dt);
        bool upSide = robotOff > sidePassage;
        switch (phase)
        {
            case Phase.Chasing:
                // Easier on a robot that's nearly out of power.
                float cruise = energy != null && energy.Energy01 < 0.3f ? cruiseSpeed * 0.82f : cruiseSpeed;
                want = gap > catchUpGap ? catchUpSpeed : cruise;
                // Up a side passage: it waits, circling, at the way out rather than trapping the robot in a dead end.
                if (upSide && gap < 18f) want = 0f;
                // Every so often, a roar and then a rush.
                if (rushLeft > 0f)
                {
                    rushLeft -= dt;
                    want = Mathf.Max(want, rushSpeed);
                    rage = 1f;
                    gape = 0.5f;
                }
                else if ((rushIn -= dt) <= rushWarning && !rushWarned && gap > lungeRange + 4f)
                {
                    rushWarned = true;
                    GameAudio.PlayUI(SoundId.GrouperRoar, 0.8f, 1.1f);
                    shake = Mathf.Max(shake, 0.7f);
                }
                else if (rushIn <= 0f)
                {
                    if (rushWarned) rushLeft = rushSeconds;
                    rushWarned = false;
                    rushIn = Random.Range(rushEvery.x, rushEvery.y);
                }
                if (rushWarned) { rage = 1f; gape = 0.7f; }
                if (cooldown <= 0f && !upSide && Vector3.Distance(grouper.MouthPoint, RobotCentre) < lungeRange)
                {
                    Enter(Phase.WindUp);
                    rushLeft = 0f;
                    rushWarned = false;
                    GameAudio.Play(SoundId.FishGrowl, grouper.MouthPoint, 1f, 0.5f);
                }
                break;
            case Phase.WindUp:
                // It slows, draws back and opens its jaw wide: the robot's cue to get out of the way.
                want = 3f;
                rage = 1f;
                gape = 1f;
                thrash = 0.25f;
                if (phaseTime >= windUpSeconds)
                {
                    Enter(Phase.Lunge);
                    shake = Mathf.Max(shake, 0.5f);
                }
                break;
            case Phase.Lunge:
                want = lungeSpeed;
                rage = 1f;
                gape = 1f - phaseTime / lungeSeconds * 0.3f;
                if (Vector3.Distance(grouper.MouthPoint, RobotCentre) <= biteRadius) Bite();
                else if (phaseTime >= lungeSeconds) { Enter(Phase.Recover); cooldown = lungeCooldown * 0.6f; }
                break;
            case Phase.Recover:
                // It shakes its head and drops back, giving the robot room.
                want = 2.5f;
                rage = 0.7f;
                gape = 0.3f;
                thrash = 1f - phaseTime / recoverSeconds;
                if (phaseTime >= recoverSeconds) Enter(Phase.Chasing);
                break;
            case Phase.Jammed:
                // Swims on to the cave mouth, jams there thrashing and roaring, then sinks back into the dark.
                float stop = total - escapeBeforeEnd - grouper.Length * 0.2f;
                if (phaseTime < 5f)
                {
                    want = at < stop ? catchUpSpeed : 0f;
                    rage = 1f;
                    gape = 0.6f + 0.4f * Mathf.Sin(Time.time * 6f);
                    thrash = at >= stop - 1f ? 1f : 0f;
                    if (at >= stop - 1f && shake < 0.3f) shake = 0.5f;
                }
                else
                {
                    want = -4f;
                    rage = 0.4f;
                    gape = 0.1f;
                    pulse?.Stop(2f);
                    rumble?.Stop(3f);
                    pulse = rumble = null;
                    if (phaseTime > 10f)
                    {
                        phase = Phase.Done;
                        grouper.gameObject.SetActive(false);
                        return;
                    }
                }
                at = Mathf.Min(at, stop);
                break;
        }
        speed = Mathf.MoveTowards(speed, want, (phase == Phase.Lunge ? 60f : 9f) * dt);
        at += speed * dt;
        // It never overtakes the robot down the passage.
        if (phase != Phase.Jammed) at = Mathf.Clamp(at, 0f, Mathf.Max(0f, robotAt - 1.5f));
        grouper.Drive(rage, gape, thrash);
        closeness = Mathf.Clamp01(1f - (Vector3.Distance(grouper.MouthPoint, RobotCentre) - 4f) / 30f);
    }

    private Vector3 RobotCentre => robotBody != null ? robotBody.worldCenterOfMass : robot.transform.position;

    private void Bite()
    {
        float before = energy != null ? energy.CurrentEnergy : 0f;
        float take = energy != null ? Mathf.Min(biteEnergy, Mathf.Max(0f, energy.CurrentEnergy - keepEnergy)) : 0f;
        if (energy != null && take > 0f) energy.Consume(take);
        float taken = energy != null ? before - energy.CurrentEnergy : 0f;
        // Thrown on down the passage, away from it.
        robot.Burst(DirectionAt(robotAt + 4f) + Vector3.up * 0.15f, knockForward, 0.6f);
        GameAudio.Play(SoundId.FishBite, grouper.MouthPoint, 1f, 0.6f);
        GameAudio.Play(SoundId.MetalHit, RobotCentre);
        FishThreatHUD.Hit(taken);
        shake = Mathf.Max(shake, 1.3f);
        Enter(Phase.Recover);
        cooldown = lungeCooldown;
    }

    /// <summary>
    /// Lays the fish along the passage with its mouth at its place on it, facing along it (lunging, its head turns to the
    /// robot), weaving a little from side to side.
    /// </summary>
    private void Place(float dt)
    {
        float l = grouper.Length;
        Vector3 head = PointAt(at), back = PointAt(at - l * 0.8f);
        Vector3 forward = head - back;
        if (phase == Phase.Lunge || phase == Phase.WindUp)
        {
            Vector3 toRobot = RobotCentre - head;
            forward = Vector3.Slerp(forward.normalized, toRobot.normalized, phase == Phase.Lunge ? 0.6f : 0.3f);
            head = Vector3.Lerp(head, RobotCentre, phase == Phase.Lunge ? Mathf.Clamp01(phaseTime / lungeSeconds) * 0.5f : 0f);
        }
        if (forward.sqrMagnitude < 1e-6f) forward = smoothForward;
        smoothForward = dt > 0f ? Vector3.Slerp(smoothForward, forward.normalized, 1f - Mathf.Exp(-dt * 6f)) : forward.normalized;
        Vector3 side = Vector3.Cross(Vector3.up, smoothForward).normalized;
        Vector3 weave = side * (Mathf.Sin(Time.time * 1.3f) * 0.8f) + Vector3.up * (Mathf.Sin(Time.time * 0.9f) * 0.4f);
        Quaternion facing = Quaternion.LookRotation(smoothForward, Vector3.up);
        grouper.transform.SetPositionAndRotation(head - smoothForward * (l * 0.5f) + weave, facing);
    }

    private void Sound(float dt)
    {
        if (pulse != null)
        {
            pulse.Volume = Mathf.Lerp(0.35f, 1f, closeness);
            pulse.Pitch = Mathf.Lerp(0.85f, 1.45f, closeness);
        }
        if (rumble != null) rumble.Volume = Mathf.Lerp(0.5f, 1f, closeness);
        // A constant tremor while it's close.
        if (phase != Phase.Jammed || phaseTime < 5f) shake = Mathf.Max(shake, closeness * 0.22f);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (shake <= 0.001f || dt <= 0f) return;
        Camera camera = Camera.main;
        if (camera != null)
        {
            float t = Time.time * 23f, strength = shake * shake;
            camera.transform.rotation *= Quaternion.Euler(
                (Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 3f * strength,
                (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 3f * strength,
                (Mathf.PerlinNoise(t, t * 0.5f) - 0.5f) * 2f * strength);
        }
        shake = Mathf.MoveTowards(shake, 0f, dt * 1.2f);
    }

    private void OnDrawGizmosSelected()
    {
        if (route == null || route.childCount < 2) return;
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.8f);
        for (int i = 10; i < route.childCount; i += 10)
            Gizmos.DrawLine(route.GetChild(i - 10).position, route.GetChild(i).position);
    }
}
