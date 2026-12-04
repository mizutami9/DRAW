using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // A respawn must never ask Box2D to separate two overlapping hand-drawn
    // bodies (potentially hundreds of colliders each). Restore normal contact
    // only after both full-size bodies have moved clear of each other.
    [DefaultExecutionOrder(9000)]
    internal sealed class RespawnCollisionProtection : MonoBehaviour
    {
        private sealed class Pair
        {
            public PlayerController2D First, Second;
            public Collider2D[] A, B;
            public bool Dirty;
            public readonly List<(Collider2D, Collider2D)> Changed = new List<(Collider2D, Collider2D)>();
        }
        private readonly List<Pair> pairs = new List<Pair>();
        private StageManager manager;

        internal static void Protect(StageManager owner, PlayerController2D player)
        {
            if (owner == null || player == null) return;
            RespawnCollisionProtection guard = owner.GetComponent<RespawnCollisionProtection>();
            if (guard == null) guard = owner.gameObject.AddComponent<RespawnCollisionProtection>();
            guard.manager = owner;
            foreach (PlayerController2D other in Object.FindObjectsByType<PlayerController2D>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (other == player || other.gameObject.scene != player.gameObject.scene) continue;
                Pair pair = guard.Find(player, other);
                if (pair == null)
                {
                    pair = new Pair { First = player, Second = other };
                    guard.pairs.Add(pair);
                }
                pair.A = player.GetComponentsInChildren<Collider2D>(true);
                pair.B = other.GetComponentsInChildren<Collider2D>(true);
                // Keep collider arrays in the same order as the stored owners.
                if (pair.First != player) (pair.A, pair.B) = (pair.B, pair.A);
                Ignore(pair);
            }
        }

        internal static bool IsProtected(StageManager owner, PlayerController2D a, PlayerController2D b)
        {
            RespawnCollisionProtection guard = owner.GetComponent<RespawnCollisionProtection>();
            return guard != null && guard.Find(a, b) != null;
        }

        private Pair Find(PlayerController2D a, PlayerController2D b)
        {
            for (int i = 0; i < pairs.Count; i++)
                if (pairs[i].First == a && pairs[i].Second == b || pairs[i].First == b && pairs[i].Second == a)
                    return pairs[i];
            return null;
        }

        internal static void RefreshBody(StageManager owner, PlayerController2D player)
        {
            RespawnCollisionProtection guard = owner.GetComponent<RespawnCollisionProtection>();
            if (guard == null) return;
            foreach (Pair pair in guard.pairs)
            {
                if (pair.First != player && pair.Second != player) continue;
                pair.Dirty = true;
            }
        }

        private static void Ignore(Pair pair)
        {
            foreach (Collider2D a in pair.A)
            foreach (Collider2D b in pair.B)
            {
                if (a == null || b == null || a.isTrigger || b.isTrigger || !a.isActiveAndEnabled || !b.isActiveAndEnabled
                    || Physics2D.GetIgnoreCollision(a, b)) continue;
                pair.Changed.Add((a, b));
                Physics2D.IgnoreCollision(a, b, true);
            }
        }

        private void FixedUpdate()
        {
            for (int i = pairs.Count - 1; i >= 0; i--)
            {
                Pair pair = pairs[i];
                if (pair.First == null || pair.Second == null) { pairs.RemoveAt(i); continue; }
                if (pair.Dirty)
                {
                    pair.A = pair.First.GetComponentsInChildren<Collider2D>(true);
                    pair.B = pair.Second.GetComponentsInChildren<Collider2D>(true);
                    Ignore(pair);
                    pair.Dirty = false;
                }
                if (manager.IsPlayerRespawning(pair.First) || manager.IsPlayerRespawning(pair.Second)
                    || pair.First.IsFriendCarried || pair.Second.IsFriendCarried
                    || !pair.First.gameObject.activeInHierarchy || !pair.Second.gameObject.activeInHierarchy) continue;
                if (!TryBounds(pair.A, out Bounds a) || !TryBounds(pair.B, out Bounds b)) continue;
                a.Expand(.12f);
                if (a.Intersects(b)) continue;
                Restore(pair);
                pairs.RemoveAt(i);
            }
        }

        private static bool TryBounds(Collider2D[] colliders, out Bounds bounds)
        {
            bounds = default;
            bool found = false;
            foreach (Collider2D collider in colliders)
            {
                if (collider == null || collider.isTrigger || !collider.isActiveAndEnabled) continue;
                if (!found) bounds = collider.bounds;
                else bounds.Encapsulate(collider.bounds);
                found = true;
            }
            return found;
        }

        private void Restore(Pair pair)
        {
            foreach (var changed in pair.Changed)
                if (changed.Item1 != null && changed.Item2 != null)
                    Physics2D.IgnoreCollision(changed.Item1, changed.Item2, false);
            // Online pairs retain their existing permanent exclusion policy.
            manager?.RefreshOnlinePlayerCollisionSafety();
        }

        private void OnDisable()
        {
            foreach (Pair pair in pairs) Restore(pair);
            pairs.Clear();
        }
    }
}
