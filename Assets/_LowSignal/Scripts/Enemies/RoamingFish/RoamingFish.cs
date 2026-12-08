using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static HudStyle;

/// <summary>
/// A hostile fish that patrols an area and hunts the robot by sight. There is no combat: the robot hides from it or
/// out-swims it, or scatters it with CHAFF. A fish that locks on when hunting (`lockOnWhenHunting`, the city's anglers)
/// can't be outswum: only breaking the line between them (behind a wall, into a building) for a few seconds, or CHAFF,
/// shakes it off. The behaviour, in order of what it does:
///  - Patrol: swims its route (the children of `route`, looped or back and forth), keeping clear of buildings, the
///    seabed and other fish by looking ahead and steering round whatever is in the way.
///  - Senses: it sees the robot within its sight range and field of view, with a clear line between them; much
///    further while the robot's LIGHT is on, and all round when close. Seeing builds its awareness: quickly when near
///    or when the robot moves fast, slowly when far or when the robot keeps still; out of sight, awareness fades. It
///    is scattered by the robot's CHAFF (see Confused). CAMO hides the robot completely, except that bumping
///    into the fish gives it away at once; against a fish that locks on, it is no use once that fish is hunting it. A fish that `hearsMovement` (the freighter's patrols) also hunts by ear: the
///    robot's jets carry far, a BOOST or a smashed wall further still (RobotNoise), while hovering slowly is nearly
///    silent; hearing the robot works like seeing it, so keeping quiet loses it.
///  - Investigate: at the suspicion level, or on hearing a ping, it swims to where it noticed something and looks
///    around. Its eyes glow amber.
///  - Chase: once aware, it chases the robot with red eyes, and lunges when close. A bite takes a chunk of energy and
///    knocks the robot away (an empty battery means SIGNAL LOST, through PowerFailure); then it swims past, turns and
///    comes again. Losing sight of the robot for a few seconds sends it to search where it was last seen, and a robot
///    that leaves its territory (too far from its route) is let go, unless it locks on. A fish given a `territory` box (the freighter's
///    hold and engine room) never swims out of it, and ignores a robot outside it, so a robot that leaves the room
///    is let go at its edge.
///  - Search, then Return: it circles the last sighting for a while, then swims back to the nearest route point.
///  - Confused: caught close to a CHAFF burst, or by one while hunting the robot, it flinches away from the sparks,
///    forgets the robot and drifts about aimlessly, its senses scrambled and its eyes flickering, until it recovers
///    and returns to its route or post. It can't notice, chase or bite the robot meanwhile.
/// A lurking fish given `beamNoticeSeconds` (the city's anglers) also notices the robot's LIGHT beam landing on it:
/// while the beam is on it, with nothing in between, its suspicion builds whether or not it can see the robot, and it comes toward the
/// light; keep the beam on it long enough and it attacks.
/// A lurking fish is an ambush predator: it drifts slowly round its post, where it
/// was placed (within `lurkWanderRadius`, pausing now and then), and after a hunt swims back there; its territory is
/// measured from the post.
/// The swimming look (tail swing and eye glow) is FishSwimMotion's; FishThreatHUD shows the robot when it is noticed
/// or hunted. Fish are not saved: they start their routes again on load.
/// </summary>
[DisallowMultipleComponent]
public class RoamingFish : MonoBehaviour
{
    public enum Mood { Patrol, Investigate, Chase, Lunge, Recover, Search, Return, Confused }

    /// <summary>Every enabled fish, in any loaded scene.</summary>
    public static readonly List<RoamingFish> All = new List<RoamingFish>();
    /// <summary>Raised when any fish bites the robot, with the energy the bite took.</summary>
    public static event Action<RoamingFish, float> Bit;
    private static float lastAnyBite = -100f;

    [Header("Route")]
    [Tooltip("The patrol route: this object's children are its points, visited in order.")]
    public Transform route;
    [Tooltip("Loop from the last point back to the first; otherwise swim back and forth along the route.")]
    public bool loop;
    [Tooltip("The route point it starts toward.")]
    [Min(0)] public int startPoint;
    [Tooltip("An ambush predator: it drifts slowly round where it was placed rather than following a route, and swims "
        + "back there after a hunt.")]
    public bool lurk;
    [Tooltip("A lurker drifts slowly round its post, never further than this, in metres. Zero holds it still.")]
    [Min(0f)] public float lurkWanderRadius = 20f;
    [Tooltip("How fast a lurker drifts round its post, in metres per second.")]
    [Min(0.1f)] public float lurkWanderSpeed = 1.7f;
    [Tooltip("Optional: the room it keeps to, a box (this object's unit cube: scale and turn it to fit; it needs no "
        + "collider). It never swims out of it, and pays no attention to a robot outside it: a chase ends at its edge, "
        + "and it swims back to its route.")]
    public Transform territory;

    [Header("Swimming")]
    [SerializeField, Min(0.1f)] private float patrolSpeed = 3.5f;
    [SerializeField, Min(0.1f)] private float investigateSpeed = 6f;
    [Tooltip("The robot hovers at 4.5 and swims at up to 12, so it can only out-swim a chase with its jets, and barely.")]
    [SerializeField, Min(0.1f)] private float chaseSpeed = 10f;
    [SerializeField, Min(0.1f)] private float lungeSpeed = 18f;
    [Tooltip("Metres per second gained or lost each second.")]
    [SerializeField, Min(0.1f)] private float acceleration = 6f;
    [Tooltip("Degrees per second it can turn while patrolling, and while hunting.")]
    [SerializeField, Min(1f)] private float patrolTurnRate = 60f;
    [SerializeField, Min(1f)] private float chaseTurnRate = 140f;
    [Tooltip("Length of the fish, nose to tail, in metres; match the model.")]
    [SerializeField, Min(0.5f)] private float bodyLength = 5.5f;
    [Tooltip("Thickness of the fish's body for collisions, in metres.")]
    [SerializeField, Min(0.1f)] private float bodyRadius = 0.6f;
    [Tooltip("How far it stays above the seabed and roofs while patrolling, and while hunting.")]
    [SerializeField, Min(0f)] private float clearance = 2.5f;
    [SerializeField, Min(0f)] private float huntingClearance = 0.9f;
    [Tooltip("How far it keeps from other fish.")]
    [SerializeField, Min(0f)] private float separation = 8f;
    [Tooltip("The highest it swims: the UnderwaterCity's swim limit is at 151 m.")]
    [SerializeField] private float ceiling = 147f;

    [Header("Senses")]
    [SerializeField, Min(1f)] private float sightRange = 50f;
    [Tooltip("How far it sees the robot while the robot's LIGHT is on.")]
    [SerializeField, Min(1f)] private float lightSightRange = 85f;
    [Tooltip("Width of its view ahead, in degrees. Within close range it senses the robot all round.")]
    [SerializeField, Range(10f, 360f)] private float fieldOfView = 90f;
    [SerializeField, Min(0f)] private float closeRange = 3f;
    [Tooltip("Shows its view as a faint cone from its eyes (FishSightCone). Never shown for a lurking fish.")]
    [SerializeField] private bool showSightCone = true;
    [Tooltip("Within this distance of its body it notices the robot at once, even camouflaged: a bump.")]
    [SerializeField, Min(0f)] private float contactRange = 2.2f;
    [Tooltip("Not used now the robot's sonar is gone; kept so saved values load.")]
    [SerializeField, Min(0f)] private float hearingRange = 55f;
    [Tooltip("Also hunts by ear: hears the robot swimming (far while its jets run, barely while it hovers), boosting "
        + "and smashing walls, through walls too. Hearing it builds awareness like seeing it.")]
    public bool hearsMovement;
    [Tooltip("Scales how far it hears the robot's own noise; 1 is normal.")]
    [SerializeField, Min(0f)] private float noiseHearing = 1f;
    [Tooltip("Awareness (0 to 1) at which it comes to look. At 1 it chases.")]
    [SerializeField, Range(0.05f, 0.95f)] private float suspicion = 0.35f;
    [Tooltip("Seconds of watching to go from unaware to chasing, at close range and at the edge of its sight.")]
    [SerializeField, Min(0.05f)] private float closeNoticeSeconds = 0.3f;
    [SerializeField, Min(0.05f)] private float farNoticeSeconds = 1.8f;
    [SerializeField, Min(0f)] private float forgetPerSecond = 0.12f;
    [Tooltip("A lurker only: seconds the robot's LIGHT beam must stay on it to go from unaware to attacking. "
        + "Suspicion comes sooner, at the suspicion level. Zero ignores the beam (the default; the city's anglers use it).")]
    [SerializeField, Min(0f)] private float beamNoticeSeconds;
    [Tooltip("Once hunting, it is locked on: it sees the robot at any range, in any direction and through CAMO, so only "
        + "breaking the line between them or CHAFF shakes it off. Off by default; the city's anglers use it.")]
    public bool lockOnWhenHunting;
    [Tooltip("Seconds out of sight before a chase becomes a search.")]
    [SerializeField, Min(0.1f)] private float loseSightSeconds = 5f;
    [Tooltip("Seconds it looks around where it noticed something, and searches where it lost the robot.")]
    [SerializeField, Min(0f)] private float investigateSeconds = 4f;
    [SerializeField, Min(0f)] private float searchSeconds = 10f;
    [Tooltip("It gives up on a robot this far from its route, unless it locks on when hunting (lockOnWhenHunting).")]
    [SerializeField, Min(5f)] private float leashDistance = 100f;

    [Header("Attack")]
    [Tooltip("How close it must be to lunge, from its head.")]
    [SerializeField, Min(0.5f)] private float lungeRange = 9f;
    [SerializeField, Min(0.1f)] private float lungeSeconds = 0.8f;
    [Tooltip("How close its head must get to the robot's centre to bite.")]
    [SerializeField, Min(0.1f)] private float biteRadius = 1.8f;
    [Tooltip("Energy a bite takes, out of PlayerEnergy's maximum (100 by default).")]
    [SerializeField, Min(0f)] private float biteEnergy = 40f;
    [Tooltip("Speed the robot is knocked away at, in metres per second.")]
    [SerializeField, Min(0f)] private float knockback = 11f;
    [Tooltip("Seconds it swims on past after a bite or a missed lunge before turning to come again.")]
    [SerializeField, Min(0f)] private float recoverSeconds = 1.6f;
    [Tooltip("Seconds between this fish's bites; any two bites by different fish are at least 1.5 s apart.")]
    [SerializeField, Min(0f)] private float biteCooldown = 2f;

    private const float Skin = 0.05f;
    private const float AnyBiteGap = 1.5f;

    private Transform[] points = new Transform[0];
    private int pointIndex;
    private int step = 1;
    private Vector3 home;
    private Vector3 homeForward;
    private Vector3 heading;
    private float speed;
    private float bank, bankVelocity;
    private Vector3 goal;
    private Vector3 lastKnown;
    private float lastSeenTime = -100f;
    private bool seeing;
    private bool litByBeam;
    private float stateTime;
    private float arrivedAt = -1f;
    private float senseClock;
    private float lastBite = -100f;
    private Vector3 avoidDirection;
    private float avoidUntil;
    private bool keptIn;
    private Vector3 wanderGoal;
    private bool hasWanderGoal;
    private float wanderPickAt;
    private float wanderPauseUntil;
    private FishSwimMotion motion;
    private float confusedUntil, fleeUntil, nextStagger;

    private UnderwaterSwimController player;
    private Rigidbody playerBody;
    private Collider playerCollider;
    private PlayerEnergy playerEnergy;
    private Camouflage camouflage;
    private Flashlight flashlight;
    private PowerFailure power;

    public Mood State { get; private set; }
    /// <summary>0 unaware of the robot, to 1, chasing it.</summary>
    public float Awareness { get; private set; }
    /// <summary>True while it is after the robot: chasing, lunging or swimming past after a bite.</summary>
    public bool IsHunting => State == Mood.Chase || State == Mood.Lunge || State == Mood.Recover;
    /// <summary>True while it is looking into something: what it glimpsed, a ping it heard, or where it lost the robot.</summary>
    public bool IsSuspicious => State == Mood.Investigate || State == Mood.Search;
    /// <summary>True while it is scattered and confused by the robot's CHAFF.</summary>
    public bool IsConfused => State == Mood.Confused;
    /// <summary>When the last CHAFF burst scattered it.</summary>
    public float ConfusedAt { get; private set; } = -100f;
    /// <summary>Whether the robot's LIGHT beam was on it at its last look (lurkers only).</summary>
    public bool LitByBeam => litByBeam;
    /// <summary>Whether it could see the robot at its last look.</summary>
    public bool SeesRobot => seeing;
    public float SuspicionLevel => suspicion;
    /// <summary>How far it sees the robot now: further while the robot's LIGHT is on.</summary>
    public float CurrentSightRange => SightRange;
    /// <summary>Width of its view ahead, in degrees.</summary>
    public float FieldOfView => fieldOfView;
    public float HearingRange => hearingRange;
    public Vector3 Head => transform.position + transform.forward * (bodyLength * 0.45f);
    /// <summary>
    /// Where it looks from: between its eyes, which on the Arapaima sit low on the head, below the line through its
    /// middle (its tall fins lift that); the head point for a fish without eyes. Its sight and its cone start here.
    /// </summary>
    public Vector3 Eyes => motion != null && motion.HasEyes ? motion.EyesCentre : Head;
    public Vector3 Velocity => heading * speed;
    public int Bites { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        All.Clear();
        Bit = null;
        lastAnyBite = -100f;
    }

    private void Awake()
    {
        motion = GetComponent<FishSwimMotion>();
        home = transform.position;
        homeForward = transform.forward;
        heading = transform.forward;
        if (route != null)
        {
            points = new Transform[route.childCount];
            for (int i = 0; i < points.Length; i++) points[i] = route.GetChild(i);
        }
        pointIndex = points.Length > 0 ? Mathf.Clamp(startPoint, 0, points.Length - 1) : 0;
        // Each fish looks at its own moments, so they don't all think on the same frame.
        senseClock = UnityEngine.Random.value * 0.1f;
        speed = patrolSpeed;
        if (showSightCone && !lurk && fieldOfView < 360f && GetComponent<FishSightCone>() == null) gameObject.AddComponent<FishSightCone>();
    }

    private void OnEnable()
    {
        All.Add(this);
        Chaff.Deployed += OnChaff;
        RobotNoise.Made += OnNoise;
    }

    private void OnDisable()
    {
        All.Remove(this);
        Chaff.Deployed -= OnChaff;
        RobotNoise.Made -= OnNoise;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        FishThreatHUD.Ensure();
        FindPlayer();
        stateTime += dt;
        senseClock += dt;
        if (senseClock >= 0.1f)
        {
            Sense(senseClock);
            senseClock = 0f;
        }
        Think();
        Swim(dt);
        if (motion != null) motion.Drive(Mathf.Clamp01(speed / chaseSpeed), EyeColour(out float glow), glow);
    }

    // ---------- Senses ----------

    private void FindPlayer()
    {
        if (player != null) return;
        player = FindFirstObjectByType<UnderwaterSwimController>();
        if (player == null) return;
        playerBody = player.GetComponent<Rigidbody>();
        playerCollider = player.GetComponent<Collider>();
        playerEnergy = player.GetComponent<PlayerEnergy>();
        camouflage = player.GetComponent<Camouflage>();
        flashlight = player.GetComponent<Flashlight>();
        power = player.GetComponent<PowerFailure>();
    }

    /// <summary>The robot can be hunted: present, under control and powered, with no cutscene playing.</summary>
    private bool PlayerAvailable => player != null && player.isActiveAndEnabled && (power == null || !power.IsDead)
        && !ShallowsCrashIntro.IsPlaying && !GuardianIntroCutscene.IsPlaying;

    /// <summary>The robot is somewhere it hunts: available, and inside its territory if it keeps to one.</summary>
    private bool RobotInReach => PlayerAvailable && InTerritory(PlayerCentre);

    private Vector3 PlayerCentre => playerCollider != null ? playerCollider.bounds.center : player.transform.position;
    private float SightRange => flashlight != null && flashlight.IsOn ? lightSightRange : sightRange;

    private void Sense(float dt)
    {
        // Scrambled by the chaff: it senses nothing at all.
        if (State == Mood.Confused)
        {
            seeing = false;
            litByBeam = false;
            Awareness = 0f;
            return;
        }
        seeing = Look(out float distance, out bool bumped);
        // Hearing the robot counts as sensing it: it can follow by ear what it can't see.
        if (!seeing && Hear(out float heardAt))
        {
            seeing = true;
            distance = heardAt;
        }
        litByBeam = !seeing && !bumped && InBeam();
        if (bumped)
            Awareness = 1f;
        else if (litByBeam)
            Awareness += dt / beamNoticeSeconds;
        else if (seeing)
        {
            float notice = Mathf.Lerp(closeNoticeSeconds, farNoticeSeconds, Mathf.InverseLerp(closeRange, SightRange, distance));
            Awareness += dt / notice * MotionFactor();
        }
        else if (!IsHunting)
            Awareness -= forgetPerSecond * dt;
        Awareness = Mathf.Clamp01(Awareness);
        if (seeing || litByBeam)
        {
            // Lit up, it knows where the light comes from.
            lastKnown = PlayerCentre;
            lastSeenTime = Time.time;
        }
    }

    /// <summary>A lurker lit by the robot's LIGHT beam: in its cone and reach, with a clear line from the lamp.</summary>
    private bool InBeam()
    {
        if (!lurk || beamNoticeSeconds <= 0f || flashlight == null || !flashlight.IsOn || flashlight.Beam == null || !RobotInReach) return false;
        Light lamp = flashlight.Beam;
        Vector3 from = lamp.transform.position;
        foreach (Vector3 point in new[] { Head, transform.position })
        {
            Vector3 to = point - from;
            float distance = to.magnitude;
            if (distance > lamp.range || distance < 0.01f) continue;
            if (Vector3.Angle(lamp.transform.forward, to) > lamp.spotAngle * 0.5f) continue;
            bool clear = true;
            foreach (RaycastHit hit in Physics.RaycastAll(from, to, distance, ~0, QueryTriggerInteraction.Ignore))
                if (!IsPlayer(hit.collider) && !hit.collider.transform.IsChildOf(transform)) { clear = false; break; }
            if (clear) return true;
        }
        return false;
    }

    /// <summary>Whether it can see the robot now, how far away, and whether the robot has bumped into it.</summary>
    private bool Look(out float distance, out bool bumped)
    {
        distance = float.PositiveInfinity;
        bumped = false;
        if (!RobotInReach) return false;
        Vector3 target = PlayerCentre, eye = Eyes;
        distance = Vector3.Distance(eye, target);
        if (DistanceToBody(target) <= contactRange)
        {
            bumped = true;
            return true;
        }
        // Once it is hunting the robot it is locked on: range, its field of view and camouflage no longer matter, and
        // only something solid between them (or CHAFF) breaks it off.
        if (lockOnWhenHunting && IsHunting) return ClearLine(eye, target);
        if (camouflage != null && camouflage.IsHidden) return false;
        if (distance > SightRange) return false;
        if (distance > closeRange && Vector3.Angle(transform.forward, target - eye) > fieldOfView * 0.5f) return false;
        return ClearLine(eye, target);
    }

    /// <summary>
    /// How far the robot's own movement can be heard, in metres: its swim jets carry 14 to 30 m with speed, hovering
    /// about 5 m at full hover speed, and keeping still makes no sound at all.
    /// </summary>
    public static float MovementNoise(UnderwaterSwimController robot, Rigidbody body)
    {
        if (robot == null || !robot.isActiveAndEnabled) return 0f;
        float moving = body != null ? body.linearVelocity.magnitude : 0f;
        if (robot.IsSwimming) return Mathf.Lerp(14f, 30f, Mathf.Clamp01(moving / 12f));
        return moving < 0.8f ? 0f : Mathf.Lerp(2f, 5f, Mathf.Clamp01(moving / 4.5f));
    }

    private bool Hear(out float distance)
    {
        distance = float.PositiveInfinity;
        if (!hearsMovement || !RobotInReach) return false;
        distance = Vector3.Distance(Head, PlayerCentre);
        return distance <= MovementNoise(player, playerBody) * noiseHearing;
    }

    private void OnNoise(Vector3 at, float radius)
    {
        if (!hearsMovement || !RobotInReach || !InTerritory(at) || State == Mood.Confused) return;
        float distance = Vector3.Distance(transform.position, at);
        if (distance > radius * noiseHearing) return;
        lastKnown = at;
        lastSeenTime = Time.time;
        // Close by, it knows exactly where the robot is; further off it comes to look.
        if (distance <= radius * noiseHearing * 0.5f)
        {
            if (!IsHunting) Enter(Mood.Chase);
            return;
        }
        if (IsHunting) return;
        Awareness = Mathf.Max(Awareness, Mathf.Min(0.95f, suspicion + 0.3f));
        Enter(Mood.Investigate);
        goal = at;
    }

    // A robot keeping still is hard to notice; one jetting about is easy.
    private float MotionFactor()
    {
        float moving = playerBody != null ? playerBody.linearVelocity.magnitude : 0f;
        return moving < 0.6f ? 0.5f : moving > 8f ? 1.5f : 1f;
    }

    private float DistanceToBody(Vector3 point)
    {
        Vector3 half = transform.forward * (bodyLength * 0.5f);
        Vector3 a = transform.position - half, b = transform.position + half;
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude);
        return Vector3.Distance(point, a + ab * t);
    }

    private bool ClearLine(Vector3 from, Vector3 to)
    {
        Vector3 between = to - from;
        foreach (RaycastHit hit in Physics.RaycastAll(from, between, between.magnitude, ~0, QueryTriggerInteraction.Ignore))
            if (!IsPlayer(hit.collider)) return false;
        return true;
    }

    private static bool IsPlayer(Collider collider) => collider.GetComponentInParent<UnderwaterSwimController>() != null;

    private void OnChaff(ChaffBurst burst)
    {
        if (!burst.Catches(transform.position, IsHunting) && !burst.Catches(Head, IsHunting)) return;
        Awareness = 0f;
        seeing = false;
        ConfusedAt = Time.time;
        confusedUntil = Time.time + burst.ConfuseSeconds;
        fleeUntil = Time.time + Mathf.Min(1.8f, burst.ConfuseSeconds * 0.35f);
        Enter(Mood.Confused);
        // Flinch away from the sparks: straight out from the burst, and a little up.
        Vector3 away = transform.position - burst.Origin;
        away = away.sqrMagnitude < 0.01f ? -heading : away.normalized;
        goal = KeepInside(transform.position + away * 14f + Vector3.up * 2f);
        heading = Vector3.Slerp(heading, away, 0.5f).normalized;
        // Sparks cling to it for a moment, so the robot sees where it went.
        WorldMarkerLayer.Mark(transform, Vector3.up * 1.2f, Red, burst.ConfuseSeconds, "FISH");
    }

    // ---------- Decisions ----------

    private void Think()
    {
        // Out of reach (gone, or out of its territory): a hunt ends there, and one keeping to a territory stops searching.
        if (!RobotInReach && (IsHunting || State == Mood.Investigate || (State == Mood.Search && territory != null)))
        {
            GiveUp();
            return;
        }
        switch (State)
        {
            case Mood.Patrol:
            case Mood.Return:
            case Mood.Search:
            case Mood.Investigate:
                if (Awareness >= 1f)
                    Enter(Mood.Chase);
                else if ((seeing || litByBeam) && Awareness >= suspicion)
                {
                    if (State != Mood.Investigate) Enter(Mood.Investigate);
                    goal = lastKnown;
                }
                else if (State == Mood.Investigate && arrivedAt >= 0f && Time.time - arrivedAt > investigateSeconds)
                    Enter(Mood.Return);
                else if (State == Mood.Search && stateTime > searchSeconds)
                {
                    Awareness = Mathf.Min(Awareness, suspicion * 0.5f);
                    Enter(Mood.Return);
                }
                break;
            case Mood.Chase:
                if (Time.time - lastSeenTime > loseSightSeconds)
                    Enter(Mood.Search);
                else if (!lockOnWhenHunting && DistanceFromRoute(PlayerCentre) > leashDistance)
                    GiveUp();
                else if (seeing && BiteReady && Vector3.Distance(Head, PlayerCentre) <= lungeRange)
                    Enter(Mood.Lunge);
                break;
            case Mood.Lunge:
                if (Vector3.Distance(Head, PlayerCentre) <= biteRadius)
                    Bite();
                else if (stateTime > lungeSeconds)
                    Enter(Mood.Recover);
                break;
            case Mood.Recover:
                if (stateTime > recoverSeconds)
                    Enter(Time.time - lastSeenTime <= loseSightSeconds ? Mood.Chase : Mood.Search);
                break;
            case Mood.Confused:
                if (Time.time > confusedUntil)
                {
                    Awareness = 0f;
                    Enter(Mood.Return);
                }
                break;
        }
    }

    private bool BiteReady => Time.time - lastBite > biteCooldown && Time.time - lastAnyBite > AnyBiteGap;

    private void Enter(Mood next)
    {
        if (next == Mood.Chase && !IsHunting)
        {
            // A lurker's strike comes out of nowhere: deeper and sudden. Either way the robot hears it's hunted.
            GameAudio.PlayAt(SoundId.FishGrowl, transform, 1f, lurk ? 0.8f : 1f);
            GameAudio.PlayUI(SoundId.HuntedSting, 0.8f);
        }
        State = next;
        stateTime = 0f;
        arrivedAt = -1f;
        switch (next)
        {
            case Mood.Search:
                goal = lastKnown;
                break;
            case Mood.Recover:
                // Swim on past and up, then turn back.
                goal = transform.position + heading * 14f + Vector3.up * 4f;
                break;
            case Mood.Return:
                pointIndex = NearestPoint();
                break;
            case Mood.Chase:
                Awareness = 1f;
                break;
        }
    }

    private void GiveUp()
    {
        Awareness = Mathf.Min(Awareness, 0.2f);
        Enter(Mood.Return);
    }

    private void Bite()
    {
        lastBite = lastAnyBite = Time.time;
        float before = playerEnergy != null ? playerEnergy.CurrentEnergy : 0f;
        if (playerEnergy != null) playerEnergy.Consume(biteEnergy);
        float taken = playerEnergy != null ? before - playerEnergy.CurrentEnergy : 0f;
        if (playerBody != null)
        {
            Vector3 away = PlayerCentre - Head;
            away = away.sqrMagnitude < 0.01f ? heading : away.normalized;
            playerBody.linearVelocity = (away + Vector3.up * 0.35f).normalized * knockback;
        }
        Bites++;
        GameAudio.Play(SoundId.FishBite, Head);
        GameAudio.Play(SoundId.MetalHit, PlayerCentre);
        Bit?.Invoke(this, taken);
        FishThreatHUD.Hit(taken);
        Enter(Mood.Recover);
    }

    // ---------- Swimming ----------

    private void Swim(float dt)
    {
        bool hunting = IsHunting;
        Vector3 target = KeepInside(Goal(out float wantSpeed));
        Vector3 desired = target - transform.position;
        desired = desired.sqrMagnitude < 0.01f ? heading : desired.normalized;

        // A lurker settled at its post only turns to face the way it was placed.
        bool settled = lurk && State == Mood.Patrol && wantSpeed <= 0f;
        if (!settled)
        {
            // Keep apart from other fish.
            foreach (RoamingFish other in All)
            {
                if (other == this) continue;
                Vector3 apart = transform.position - other.transform.position;
                float distance = apart.magnitude;
                if (distance > 0.01f && distance < separation) desired += apart / distance * (1f - distance / separation) * 1.5f;
            }
            // Stay off the seabed and roofs, and under the swim limit.
            float floor = hunting ? huntingClearance : clearance;
            if (floor > 0f && Physics.Raycast(transform.position, Vector3.down, out RaycastHit below, floor + bodyRadius, ~0, QueryTriggerInteraction.Ignore)
                && !IsPlayer(below.collider))
                desired += Vector3.up * (2f * (1f - below.distance / (floor + bodyRadius)));
            if (transform.position.y > ceiling) desired += Vector3.down;
            float upTo = State == Mood.Chase || State == Mood.Lunge ? Vector3.Distance(transform.position, target) : float.PositiveInfinity;
            desired = Avoid(desired.normalized, wantSpeed, upTo);
        }

        float turnRate = State == Mood.Lunge ? chaseTurnRate * 1.6f : hunting || State == Mood.Confused ? chaseTurnRate : patrolTurnRate;
        Vector3 previous = heading;
        heading = Vector3.RotateTowards(heading, desired, turnRate * Mathf.Deg2Rad * dt, 0f);
        // Fish don't swim straight up or down.
        if (Mathf.Abs(heading.y) > 0.8f)
        {
            Vector3 flat = new Vector3(heading.x, 0f, heading.z);
            flat = flat.sqrMagnitude < 0.0001f ? transform.forward : flat.normalized;
            heading = (flat * 0.6f + Vector3.up * Mathf.Sign(heading.y) * 0.8f).normalized;
        }
        speed = Mathf.MoveTowards(speed, wantSpeed, (State == Mood.Lunge ? acceleration * 5f : acceleration) * dt);
        Move(heading * (speed * dt));

        // Bank into turns, like a fish leaning round a bend.
        float yawRate = Vector3.SignedAngle(Flat(previous), Flat(heading), Vector3.up) / dt;
        bank = Mathf.SmoothDamp(bank, Mathf.Clamp(-yawRate * 0.3f, -30f, 30f), ref bankVelocity, 0.3f);
        transform.rotation = Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(0f, 0f, bank);
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>Where it is heading now, and how fast it wants to go.</summary>
    private Vector3 Goal(out float wantSpeed)
    {
        Vector3 position = transform.position;
        switch (State)
        {
            case Mood.Chase:
                wantSpeed = chaseSpeed;
                // Aim a little ahead of a moving robot.
                return seeing ? PlayerCentre + PlayerVelocity * 0.4f : lastKnown;
            case Mood.Lunge:
                wantSpeed = lungeSpeed;
                return PlayerCentre + PlayerVelocity * 0.15f;
            case Mood.Recover:
                wantSpeed = patrolSpeed * 1.3f;
                return goal;
            case Mood.Investigate:
            case Mood.Search:
                // Something at or past the edge of its territory is looked into from just inside it.
                goal = KeepInside(goal);
                bool arrived = Vector3.Distance(position, goal) < 4f;
                if (arrived && arrivedAt < 0f) arrivedAt = Time.time;
                if (arrived)
                {
                    // Look around: wander near the spot.
                    Vector2 around = UnityEngine.Random.insideUnitCircle * 9f;
                    goal = (State == Mood.Search ? lastKnown : goal) + new Vector3(around.x, UnityEngine.Random.Range(-1f, 2f), around.y);
                }
                wantSpeed = arrivedAt >= 0f ? patrolSpeed : investigateSpeed;
                return goal;
            case Mood.Confused:
                if (Time.time < fleeUntil)
                {
                    wantSpeed = investigateSpeed;
                    return goal;
                }
                // Staggering about: a new direction every second or so, slowly.
                if (Time.time >= nextStagger || Vector3.Distance(position, goal) < 2f)
                {
                    nextStagger = Time.time + UnityEngine.Random.Range(0.6f, 1.4f);
                    Vector2 around = UnityEngine.Random.insideUnitCircle * 6f;
                    goal = KeepInside(position + new Vector3(around.x, UnityEngine.Random.Range(-1.5f, 1.5f), around.y));
                }
                wantSpeed = patrolSpeed * 0.55f;
                return goal;
            case Mood.Return:
            default:
                if (lurk) return Post(out wantSpeed);
                wantSpeed = patrolSpeed;
                return PatrolPoint();
        }
    }

    /// <summary>
    /// A lurker's goal: back to its post after a hunt, then drifting slowly round it, from one open spot to the next
    /// with a short pause at each. With no wander radius it holds still there, facing the way it was placed.
    /// </summary>
    private Vector3 Post(out float wantSpeed)
    {
        float settleRange = Mathf.Max(1.5f, lurkWanderRadius);
        if (State == Mood.Return && Vector3.Distance(transform.position, home) > settleRange)
        {
            wantSpeed = patrolSpeed;
            return home;
        }
        if (State == Mood.Return)
        {
            State = Mood.Patrol;
            hasWanderGoal = false;
        }
        if (lurkWanderRadius <= 0f)
        {
            wantSpeed = 0f;
            return transform.position + homeForward * 4f;
        }
        bool arrived = Vector3.Distance(transform.position, wanderGoal) < 1.5f;
        if (arrived && wanderPauseUntil <= 0f) wanderPauseUntil = Time.time + UnityEngine.Random.Range(0.5f, 2f);
        // A new spot once it has rested at this one, or if it can't get there.
        if (!hasWanderGoal || (arrived && Time.time > wanderPauseUntil) || Time.time - wanderPickAt > 20f)
        {
            wanderGoal = PickWanderSpot();
            hasWanderGoal = true;
            wanderPickAt = Time.time;
            wanderPauseUntil = 0f;
            arrived = false;
        }
        // Resting: hang there, barely moving, still facing the way it came.
        wantSpeed = arrived ? 0.15f : lurkWanderSpeed;
        return arrived ? transform.position + heading * 4f : wanderGoal;
    }

    /// <summary>A spot in open water near its post that it can swim to in a straight line from the post.</summary>
    private Vector3 PickWanderSpot()
    {
        for (int i = 0; i < 8; i++)
        {
            Vector2 around = UnityEngine.Random.insideUnitCircle * lurkWanderRadius;
            Vector3 spot = KeepInside(home + new Vector3(around.x, UnityEngine.Random.Range(-3f, 3f), around.y));
            Vector3 toSpot = spot - home;
            float distance = toSpot.magnitude;
            if (distance < 2f) continue;
            if (!Physics.SphereCast(home, bodyRadius * 1.3f, toSpot / distance, out _, distance + bodyLength * 0.5f, ~0, QueryTriggerInteraction.Ignore))
                return spot;
        }
        return home;
    }

    /// <summary>Where a lurker keeps watch: where it was placed.</summary>
    public Vector3 PostPosition => home;

    private Vector3 PlayerVelocity => playerBody != null ? playerBody.linearVelocity : Vector3.zero;

    private Vector3 PatrolPoint()
    {
        if (points.Length == 0)
        {
            // Without a route it drifts round where it started.
            if (Vector3.Distance(transform.position, goal) < 4f || goal == Vector3.zero)
            {
                Vector2 around = UnityEngine.Random.insideUnitCircle * 20f;
                goal = home + new Vector3(around.x, UnityEngine.Random.Range(-3f, 3f), around.y);
            }
            return goal;
        }
        Vector3 point = points[pointIndex] != null ? KeepInside(points[pointIndex].position) : transform.position;
        if (Vector3.Distance(transform.position, point) > 4f) return point;
        if (State == Mood.Return) State = Mood.Patrol;
        if (points.Length > 1)
        {
            if (loop)
                pointIndex = (pointIndex + 1) % points.Length;
            else
            {
                if (pointIndex + step < 0 || pointIndex + step >= points.Length) step = -step;
                pointIndex += step;
            }
        }
        return points[pointIndex] != null ? points[pointIndex].position : point;
    }

    private int NearestPoint()
    {
        int best = 0;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < points.Length; i++)
        {
            if (points[i] == null) continue;
            float distance = Vector3.Distance(transform.position, points[i].position);
            if (distance < bestDistance) { best = i; bestDistance = distance; }
        }
        return best;
    }

    /// <summary>How far a point is from the patrol route, or from where the fish started without one.</summary>
    public float DistanceFromRoute(Vector3 point)
    {
        if (points.Length == 0) return Vector3.Distance(point, home);
        if (points.Length == 1) return Vector3.Distance(point, points[0].position);
        float best = float.PositiveInfinity;
        int segments = loop ? points.Length : points.Length - 1;
        for (int i = 0; i < segments; i++)
        {
            Vector3 a = points[i].position, b = points[(i + 1) % points.Length].position, ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            best = Mathf.Min(best, Vector3.Distance(point, a + ab * t));
        }
        return best;
    }

    /// <summary>Steers round whatever is ahead: the clear direction nearest the one it wants.</summary>
    private Vector3 Avoid(Vector3 desired, float wantSpeed, float upTo)
    {
        // Looking no further than what it's going for: a lamp post behind the robot is no reason to swerve off it.
        float lookAhead = Mathf.Min(bodyLength * 0.5f + 2f + wantSpeed, upTo);
        if (Time.time < avoidUntil && Clear(avoidDirection, lookAhead))
            return Vector3.Slerp(avoidDirection, desired, 0.15f).normalized;
        if (Clear(desired, lookAhead)) return desired;
        Vector3 side = Vector3.Cross(Vector3.up, desired);
        if (side.sqrMagnitude < 0.0001f) side = transform.right;
        side.Normalize();
        Vector3 best = -heading;
        float bestScore = float.NegativeInfinity;
        foreach (float pitch in new[] { 0f, 35f, -30f })
        foreach (float yaw in new[] { 30f, -30f, 60f, -60f, 95f, -95f, 140f, -140f })
        {
            Vector3 direction = Quaternion.AngleAxis(yaw, Vector3.up) * (Quaternion.AngleAxis(-pitch, side) * desired);
            if (!Clear(direction, lookAhead)) continue;
            // The nearest to where it wants to go, keeping to the same side it last chose.
            float score = Vector3.Dot(direction, desired) + (avoidUntil > 0f ? 0.2f * Vector3.Dot(direction, avoidDirection) : 0f);
            if (score > bestScore) { best = direction; bestScore = score; }
        }
        avoidDirection = best.normalized;
        avoidUntil = Time.time + 0.5f;
        return avoidDirection;
    }

    private bool Clear(Vector3 direction, float distance)
    {
        foreach (RaycastHit hit in Physics.SphereCastAll(transform.position, bodyRadius * 1.3f, direction, distance, ~0, QueryTriggerInteraction.Ignore))
            // Hits overlapping at the start (zero distance) don't say which way is blocked; Move stops the fish at walls.
            if (hit.distance > 0f && !IsPlayer(hit.collider)) return false;
        return true;
    }

    // Moves by the step, stopping at and sliding along anything solid (the robot excepted: it bites that).
    private void Move(Vector3 stepBy)
    {
        float distance = stepBy.magnitude;
        if (distance < 0.00001f) return;
        Vector3 direction = stepBy / distance;
        Vector3 half = transform.forward * (bodyLength * 0.35f);
        Vector3 position = transform.position;
        if (Sweep(position, half, direction, distance + Skin, out RaycastHit hit))
        {
            float allowed = Mathf.Max(0f, hit.distance - Skin);
            position += direction * allowed;
            Vector3 slide = Vector3.ProjectOnPlane(direction * (distance - allowed), hit.normal);
            if (slide.sqrMagnitude > 0.000001f && !Sweep(position, half, slide.normalized, slide.magnitude + Skin, out _))
                position += slide;
            Vector3 along = Vector3.ProjectOnPlane(heading, hit.normal);
            if (along.sqrMagnitude > 0.01f) heading = along.normalized;
        }
        else
            position += stepBy;
        // At the edge of its territory it slides along it, as along a wall. One that starts outside swims in freely,
        // and is kept in from then on.
        if (territory != null && !keptIn) keptIn = InBody(transform.position);
        if (territory != null && keptIn && !InBody(position))
        {
            Vector3 kept = KeepInside(position), outward = position - kept;
            position = kept;
            Vector3 along = Vector3.ProjectOnPlane(heading, outward.normalized);
            if (outward.sqrMagnitude > 1e-8f && along.sqrMagnitude > 0.01f) heading = along.normalized;
        }
        transform.position = position;
    }

    // ---------- Territory ----------

    /// <summary>Whether a point is inside its territory; anywhere is, for a fish without one.</summary>
    public bool InTerritory(Vector3 point) => territory == null || InBox(territory.InverseTransformPoint(point), Vector3.zero);

    private static bool InBox(Vector3 local, Vector3 inset) =>
        Mathf.Abs(local.x) <= 0.5f - inset.x && Mathf.Abs(local.y) <= 0.5f - inset.y && Mathf.Abs(local.z) <= 0.5f - inset.z;

    // Where its centre may go so its whole body stays inside, in the box's own units: half its length in from each
    // side (its head reaches the side), and in from the top and bottom by as much as its head rises or dips.
    private Vector3 BodyInset()
    {
        Vector3 size = territory.lossyScale;
        float across = bodyLength * 0.5f, up = bodyLength * 0.3f + bodyRadius;
        return new Vector3(Mathf.Min(0.45f, across / Mathf.Max(0.01f, Mathf.Abs(size.x))), Mathf.Min(0.45f, up / Mathf.Max(0.01f, Mathf.Abs(size.y))),
            Mathf.Min(0.45f, across / Mathf.Max(0.01f, Mathf.Abs(size.z))));
    }

    private bool InBody(Vector3 point) => territory == null || InBox(territory.InverseTransformPoint(point), BodyInset());

    /// <summary>The nearest point to the given one that its centre may reach inside its territory.</summary>
    private Vector3 KeepInside(Vector3 point)
    {
        if (territory == null) return point;
        Vector3 inset = BodyInset(), local = territory.InverseTransformPoint(point);
        local.x = Mathf.Clamp(local.x, inset.x - 0.5f, 0.5f - inset.x);
        local.y = Mathf.Clamp(local.y, inset.y - 0.5f, 0.5f - inset.y);
        local.z = Mathf.Clamp(local.z, inset.z - 0.5f, 0.5f - inset.z);
        return territory.TransformPoint(local);
    }

    private bool Sweep(Vector3 position, Vector3 half, Vector3 direction, float distance, out RaycastHit nearest)
    {
        nearest = default;
        bool found = false;
        foreach (RaycastHit hit in Physics.CapsuleCastAll(position - half, position + half, bodyRadius, direction, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            // Already-overlapping hits report zero distance; skip them rather than freeze in place.
            if (IsPlayer(hit.collider) || hit.distance <= 0f) continue;
            if (!found || hit.distance < nearest.distance) { nearest = hit; found = true; }
        }
        return found;
    }

    private Color EyeColour(out float glow)
    {
        if (State == Mood.Confused)
        {
            // Flickering, like a shorted-out light.
            glow = UnityEngine.Random.value < 0.3f ? 0.1f : UnityEngine.Random.Range(0.6f, 1.8f);
            return Ice;
        }
        if (IsHunting) { glow = 2.2f; return Red; }
        if (IsSuspicious) { glow = 1.3f; return Amber; }
        glow = 0.6f;
        return new Color(0.3f, 0.95f, 0.85f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0.2f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, sightRange);
        if (territory != null)
        {
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.6f);
            Gizmos.matrix = territory.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
            Gizmos.matrix = Matrix4x4.identity;
        }
        if (route == null || route.childCount == 0) return;
        Gizmos.color = Color.red;
        for (int i = 0; i < route.childCount; i++)
        {
            int next = i + 1;
            if (next >= route.childCount && !loop) break;
            Gizmos.DrawLine(route.GetChild(i).position, route.GetChild(next % route.childCount).position);
            Gizmos.DrawWireSphere(route.GetChild(i).position, 0.6f);
        }
    }
}
