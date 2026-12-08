using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Something the robot can use with the interact key (F) when it's close, such as a container door, a locker, a code
/// panel or a recharge station. InteractionPrompt (made automatically) shows the nearest one in reach with a clear line
/// to it, as a keycap and an action, and either acts on a press or, with HoldSeconds, fills a bar while F is held.
/// Subclasses say what the prompt reads and what happens.
/// </summary>
public abstract class Interactable : MonoBehaviour
{
    /// <summary>Every enabled interactable, in any loaded scene.</summary>
    public static readonly List<Interactable> All = new List<Interactable>();

    [Tooltip("How close the robot must be to the focus point, in metres.")]
    [SerializeField, Min(0.5f)] private float reach = 4f;
    [Tooltip("The point the robot must be near and see, relative to this object.")]
    [SerializeField] private Vector3 focusOffset = Vector3.zero;

    public float Reach => reach;
    public Vector3 Focus => transform.TransformPoint(focusOffset);

    /// <summary>The action, in capitals: OPEN CONTAINER.</summary>
    public abstract string Prompt { get; }
    /// <summary>Seconds F must be held; zero acts on a press.</summary>
    public virtual float HoldSeconds => 0f;
    /// <summary>Whether it can be used now; unavailable ones show no prompt.</summary>
    public virtual bool Available => true;
    /// <summary>Colliders that belong to it, so they don't count as blocking the view of it. Its own children by default.</summary>
    public virtual bool Owns(Collider collider) => collider.transform.IsChildOf(transform);

    public abstract void Interact(UnderwaterSwimController robot);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => All.Clear();

    protected virtual void OnEnable()
    {
        All.Add(this);
        InteractionPrompt.Ensure();
    }

    protected virtual void OnDisable() => All.Remove(this);

    protected virtual void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(Focus, reach);
    }
}
