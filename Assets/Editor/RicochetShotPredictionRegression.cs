using System;
using System.Collections.Generic;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public static class RicochetShotPredictionRegression
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        private const float Tolerance = 0.002f;

        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject root = new GameObject("Ricochet prediction regression");
            try
            {
                StageRicochetChallengeController stage = root.AddComponent<StageRicochetChallengeController>();
                StageManager manager = AddChild(root.transform, "Stage Manager", Vector2.zero)
                    .AddComponent<StageManager>();
                SetField(manager, "currentStageId", "10-3");
                StageGunSystem gunSystem = root.AddComponent<StageGunSystem>();
                SetField(gunSystem, "stageManager", manager);
                StageGun gun = AddChild(root.transform, "Handgun", Vector2.zero).AddComponent<StageGun>();
                SetField(gun, "system", gunSystem);

                gun.UpdateHeldPose(Vector2.zero, Vector2.up);
                object muzzleUnderRemoteAim = gun.GetType().GetMethod("GetMuzzleForDirection", Instance)
                    .Invoke(gun, new object[] { Vector2.zero, Vector2.right });
                gun.UpdateHeldPose(Vector2.zero, new Vector2(0.2f, 0f));
                if (!gun.TryGetCurrentShotRay(out Vector2 origin, out Vector2 direction))
                    throw new Exception("10-3 did not resolve an aimed shot.");
                CheckNear(origin, gun.MuzzleWorldPosition, "muzzle origin");
                CheckNear(origin, (Vector2)muzzleUnderRemoteAim, "host validation with stale aim");
                CheckNear(direction, Vector2.right, "close mouse aim follows the barrel");

                AddReflector(root.transform, origin + new Vector2(4f, 0f));
                AddReflector(root.transform, origin + new Vector2(3.86f, 4f));
                GameObject wall = AddChild(root.transform, "Terminal wall", origin + new Vector2(8f, 4f));
                wall.AddComponent<BoxCollider2D>().size = new Vector2(0.2f, 2f);
                Physics2D.SyncTransforms();
                Call(stage, "BuildPredictedRoute", origin, direction, "shooter");
                var points = (List<Vector2>)stage.GetType().GetField("predictedRoute", Instance).GetValue(stage);
                if (points.Count != 4) throw new Exception($"Expected two reflectors and a wall, got {points.Count} points.");
                CheckNear((points[2] - points[1]).normalized, Vector2.up, "first reflection");
                CheckNear((points[3] - points[2]).normalized, Vector2.right, "second reflection");

                StageGunBullet.Create(root.transform, gunSystem, 1, "shooter", origin, direction, true);
                StageGunBullet authoritative = root.GetComponentInChildren<StageGunBullet>();
                StageGunBullet.Create(root.transform, null, 2, "shooter", origin, direction, false);
                StageGunBullet[] bullets = root.GetComponentsInChildren<StageGunBullet>();
                StageGunBullet replica = bullets[0] == authoritative ? bullets[1] : bullets[0];

                CheckRicochets(authoritative, points);
                CheckRicochets(replica, points);
                Call(replica, "AdvanceRicochet", 20f);
                CheckNear(replica.transform.position, points[3], "replica stops at predicted wall");

                Debug.Log("[RICOCHET PREDICTION] PASS / muzzle, two stationary reflections, host and replica");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void CheckRicochets(StageGunBullet bullet, List<Vector2> points)
        {
            CheckNear(bullet.transform.position, points[0], "launch position");
            // Advance in small increments to exercise actual frame-sized sweeps.
            const float frameDistance = 0.29f;
            for (int segment = 0; segment < points.Count - 2; segment++)
            {
                Vector2 incoming = (points[segment + 1] - points[segment]).normalized;
                Vector2 outgoing = (points[segment + 2] - points[segment + 1]).normalized;
                bool reflected = false;
                for (int frame = 0; frame < 30; frame++)
                {
                    Call(bullet, "AdvanceRicochet", frameDistance);
                    Vector2 facing = bullet.transform.right;
                    Vector2 position = bullet.transform.position;
                    if (Vector2.Dot(facing, incoming) > 0.99f)
                    {
                        CheckNear(Vector2.Dot(position - points[segment], incoming) * incoming,
                            position - points[segment], "incoming segment");
                        continue;
                    }

                    CheckNear(facing, outgoing, "outgoing direction");
                    Vector2 afterImpact = position - points[segment + 1];
                    CheckNear(Vector2.Dot(afterImpact, outgoing) * outgoing,
                        afterImpact, "outgoing segment");
                    reflected = true;
                    break;
                }
                if (!reflected) throw new Exception($"Bullet failed to reflect at point {segment + 1}.");
            }
        }

        private static void AddReflector(Transform parent, Vector2 position)
        {
            GameObject avatar = AddChild(parent, "Static reflector", position);
            avatar.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            avatar.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            avatar.AddComponent<BoxCollider2D>().size = new Vector2(2f, 0.2f);
            avatar.AddComponent<PlayerController2D>().enabled = false;
        }

        private static GameObject AddChild(Transform parent, string name, Vector2 position)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(parent, false);
            child.transform.position = position;
            return child;
        }

        private static void SetField(object target, string name, object value)
            => target.GetType().GetField(name, Instance).SetValue(target, value);

        private static void Call(object target, string name, params object[] args)
            => target.GetType().GetMethod(name, Instance).Invoke(target, args);

        private static void CheckNear(Vector2 actual, Vector2 expected, string label)
        {
            if (Vector2.Distance(actual, expected) > Tolerance)
                throw new Exception($"{label}: expected {expected}, got {actual}.");
        }
    }
}
