using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public static class DrawGeometrySpawnRegression
    {
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static int checks, accepted, rejected;
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Visuals();
            for (int world = 1; world <= 15; world++)
            for (int stage = 1; stage <= 3; stage++) Starts($"{world}-{stage}");
            Debug.Log($"[DRAW GEOMETRY SPAWN] PASS {checks} assertions; 5 species exact draft vertices; 45 authored starts x 1-4 slots x 3 large shapes; accepted={accepted}, rejected={rejected}");
        }

        static void Visuals()
        {
            foreach (DrawManager.Species species in Enum.GetValues(typeof(DrawManager.Species)))
            {
                var fixture = new GameObject("Drawing parity " + species);
                try
                {
                    var editor = new GameObject("Inactive drawing data"); editor.transform.SetParent(fixture.transform); editor.SetActive(false);
                    var draw = editor.AddComponent<DrawManager>();
                    Call(draw, "InitializeDrawings"); Set(draw, "initialized", true);
                    Set(draw, "currentSpecies", species); Call(draw, "UseSpeciesDrawings", species);
                    foreach (var part in draw.GetCurrentParts())
                    {
                        var points = (List<Vector2>)draw.GetPoints(part); points.Clear();
                        // Dense closed outline, a very short feature, and separate
                        // face/detail strokes must all survive build and restore.
                        for (int i = 0; i <= 360; i++)
                        {
                            float angle = i * Mathf.PI * 2f / 360f;
                            float radius = 70f + Mathf.Sin(i * 1.7f) * 7f;
                            points.Add(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
                        }
                        points.Add(new Vector2(float.NaN, float.NaN));
                        points.Add(Vector2.zero); points.Add(new Vector2(.05f, .08f));
                        points.Add(new Vector2(float.NaN, float.NaN));
                        points.Add(new Vector2(10, 10)); points.Add(new Vector2(12, 10));
                    }
                    var actor = MakePlayer(fixture.transform, "Actor", Vector2.one);
                    var builder = actor.gameObject.AddComponent<BodyBuilder>(); Call(builder, "Awake");
                    Set(draw, "bodyBuilder", builder);
                    var preview = StageDrawPreviewSync.Capture(draw);
                    builder.BuildFromDrawing(draw);
                    Compare(builder, preview, species + " after build");
                    builder.RestoreAfterRespawnOrRetry();
                    Compare(builder, preview, species + " after retry");
                    Check(((HashSet<Collider2D>)Get(builder, "drawnStrokeColliders")).Count <= 40, "drawn physics stays bounded " + species);
                }
                finally { Object.DestroyImmediate(fixture); }
            }
        }

        static void Compare(BodyBuilder builder, StageDrawPreviewSync.Frame preview, string label)
        {
            var root = (Transform)Get(builder, "bodyRoot");
            var lines = root.GetComponentsInChildren<LineRenderer>();
            // A single point has no drawable edge in either LineRenderer path.
            var strokes = Array.FindAll(preview.Strokes, stroke => stroke.Points.Length >= 2);
            Check(lines.Length == strokes.Length, "one visual per original stroke " + label
                + " actual=" + lines.Length + " expected=" + preview.Strokes.Length
                + " actual points=" + string.Join(",", Array.ConvertAll(lines, line => line.positionCount.ToString()))
                + " expected points=" + string.Join(",", Array.ConvertAll(preview.Strokes, stroke => stroke.Points.Length.ToString())));
            for (int i = 0; i < lines.Length; i++)
            {
                var expected = strokes[i]; var line = lines[i];
                Check(line.positionCount == expected.Points.Length, "all vertices retained " + label);
                Check(Mathf.Abs(line.startWidth - expected.Width) < .00001f, "brush width matches " + label);
                for (int j = 0; j < line.positionCount; j++)
                    Check(Vector3.Distance(root.InverseTransformPoint(line.transform.TransformPoint(line.GetPosition(j))), expected.Points[j]) < .00001f,
                        "vertex parity " + label + " " + i + "/" + j);
            }
        }

        static void Starts(string id)
        {
            var fixture = new GameObject("Start audit " + id);
            try
            {
                var data = JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/" + id).text);
                var service = new GameObject("Inactive manager"); service.transform.SetParent(fixture.transform); service.SetActive(false);
                var manager = service.AddComponent<StageManager>();
                Set(manager, "currentStageId", id); Set(manager, "groundLayer", (LayerMask)(~0));
                var factory = fixture.AddComponent<StageObjectFactory>(); factory.ConfigureStageVisualTheme(id, fixture.transform);
                var marker = new GameObject("Spawn"); marker.transform.SetParent(fixture.transform);
                foreach (var item in data.objects)
                {
                    if (item.type == StageObjectType.Spawn) marker.transform.position = item.position;
                    if (item.type == StageObjectType.Platform || item.type == StageObjectType.StageBoundary
                        || item.type == StageObjectType.OneWayPlatform) factory.Create(item, fixture.transform);
                }
                Set(manager, "spawnPoint", marker.transform);
                var locals = (IList)Get(manager, "localPlayers");
                var actors = new List<PlayerController2D>();
                for (int n = 0; n < 4; n++) actors.Add(MakePlayer(fixture.transform, "Large player " + n, new Vector2(8, 5)));
                Physics2D.SyncTransforms();
                if (id == "1-1")
                {
                    locals.Add(actors[0]);
                    // Reproduce the previous sequence: a body beside the wall
                    // is first grounded, then ejected vertically below the floor.
                    Call(manager, "TeleportPlayerWithoutPhysics", actors[0], marker.transform.position);
                    Call(manager, "AlignPlayerBottomToGround", actors[0], marker.transform.position, true);
                    Call(manager, "LiftPlayerOutOfGround", actors[0]);
                    Check(actors[0].transform.position.y < marker.transform.position.y - 3, "legacy 1-1 downward ejection reproduced");
                    Call(manager, "RespawnPlayer", actors[0], Vector3.zero, false, true, true);
                    Check(actors[0].GetComponent<BoxCollider2D>().bounds.min.y > -.65f, "1-1 large body respawns above actual start floor");
                    Check(!(bool)Call(manager, "HasStageSolidOverlap", actors[0]), "1-1 large body is clear of wall and floor");
                    locals.Clear();
                }
                if(id=="1-1" || id=="6-3")
                {
                    locals.Add(actors[0]);
                    foreach(float width in new[]{1.58741f,2.5f,2.54321f,3.19121f,7.12345f})
                    {
                        actors[0].GetComponent<BoxCollider2D>().size=new Vector2(width,3);
                        Physics2D.SyncTransforms();
                        object[] args={actors[0],marker.transform.position,null,true};
                        Check((bool)Call(manager,"TryPlaceAtSafeSpawn",args),id+" non-integer width that fits the start floor is accepted "+width);
                    }
                    locals.Clear();
                }
                foreach (Vector2 shape in new[] {new Vector2(8,5),new Vector2(14,3),new Vector2(3,14)})
                for (int count = 1; count <= 4; count++)
                {
                    locals.Clear();
                    for (int n = 0; n < count; n++)
                    {
                        actors[n].GetComponent<BoxCollider2D>().size = shape;
                        actors[n].transform.position = new Vector3(200+n*20, 100, 0); locals.Add(actors[n]);
                    }
                    Physics2D.SyncTransforms();
                    for (int slot = 0; slot < count; slot++)
                    {
                        var actor = actors[slot]; Vector3 before = actor.transform.position;
                        object[] args = {actor, marker.transform.position, null, true};
                        bool fits = (bool)Call(manager, "TryPlaceAtSafeSpawn", args);
                        if (fits)
                        {
                            accepted++;
                            Check(!(bool)Call(manager, "HasStageSolidOverlap", actor), id + " accepted body does not intersect stage");
                            object[] ground = {new Vector3(actor.transform.position.x, marker.transform.position.y, 0), null, false};
                            if ((bool)Call(manager, "TryFindGroundSurfaceBelow", ground))
                                Check(actor.GetComponent<BoxCollider2D>().bounds.min.y >= (float)ground[1] - .02f, id + " accepted body is above start floor");
                        }
                        else { rejected++; Check(Vector3.Distance(before, actor.transform.position)<.001f, id+" rejected body does not get teleported below floor"); }
                    }
                }
                Debug.Log("[DRAW GEOMETRY SPAWN] audited " + id);
            }
            finally { Object.DestroyImmediate(fixture); }
        }
        static PlayerController2D MakePlayer(Transform parent, string name, Vector2 size)
        {
            var go = new GameObject(name); go.transform.SetParent(parent);
            var body = go.AddComponent<Rigidbody2D>(); body.bodyType = RigidbodyType2D.Kinematic;
            go.AddComponent<BoxCollider2D>().size = size;
            var grainSensor = new GameObject("Grain-only sensor outside the body");
            grainSensor.layer = 30;grainSensor.transform.SetParent(go.transform,false);
            grainSensor.transform.localPosition = new Vector3(-30,-20,0);
            grainSensor.AddComponent<BoxCollider2D>().size = new Vector2(8,8);
            var player = go.AddComponent<PlayerController2D>(); player.enabled = false; return player;
        }
        static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
        static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
        static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,F|BindingFlags.Static).Invoke(o,args);
        static void Check(bool ok,string message) {if(!ok)throw new Exception("[DRAW GEOMETRY SPAWN] "+message);checks++;}
    }
}
