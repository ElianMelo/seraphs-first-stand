using Unity.Collections;
using UnityEngine;

// Cached view of the player for the swarm systems: position, aim point and the instance ids of
// the player's own colliders (so batched sphere casts can tell player hits from world hits).
public class SwarmPlayer
{
    private static SwarmPlayer current;
    private static int lastFrame = -1;

    public PlayerHealth Health { get; private set; }
    public Vector3 Position { get; private set; }
    public Vector3 AimPoint { get; private set; }

    public static SwarmPlayer Current
    {
        get
        {
            if (lastFrame == Time.frameCount && current != null) return current;
            lastFrame = Time.frameCount;
            if (current == null || !current.Health)
            {
                var h = Object.FindFirstObjectByType<PlayerHealth>();
                current = h ? new SwarmPlayer { Health = h } : null;
            }
            if (current == null) return null;
            current.Position = current.Health.transform.position;
            current.AimPoint = current.Health.AimPoint;
            return current;
        }
    }

    public void FillColliderIds(ref NativeList<EntityId> ids)
    {
        ids.Clear();
        foreach (var c in Health.GetComponentsInChildren<Collider>())
            ids.Add(c.GetEntityId());
    }
}
