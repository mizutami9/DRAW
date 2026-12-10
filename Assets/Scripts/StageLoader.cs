using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed class StageLoader : MonoBehaviour
    {
        [SerializeField] private Transform stageRoot;
        [SerializeField] private GameObject fallbackStageRoot;
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private StageObjectFactory objectFactory;

        private bool hasStageFallBoundary;
        private float stageFallBoundaryY;
        private readonly StageCameraContentBounds stageCameraBounds = new StageCameraContentBounds();
        private Vector3 fallbackSpawnPosition;
        private bool fallbackSpawnCaptured;
        public StageData CurrentStageData { get; private set; }
        public Transform LoadedStageRoot => stageRoot;

        private void Awake()
        {
            if (spawnPoint == null) return;
            fallbackSpawnPosition = spawnPoint.position;
            fallbackSpawnCaptured = true;
        }

        public int CountLoadedCollectibles(StageObjectType type)
        {
            if (stageRoot == null)
            {
                return 0;
            }

            StageCollectible[] collectibles = stageRoot.GetComponentsInChildren<StageCollectible>(false);
            int count = 0;
            for (int i = 0; i < collectibles.Length; i++)
            {
                if (collectibles[i] != null && collectibles[i].CollectibleType == type)
                {
                    count++;
                }
            }
            return count;
        }

        public StageCollectible FindLoadedCollectible(string objectId)
        {
            if (stageRoot == null || string.IsNullOrEmpty(objectId))
            {
                return null;
            }

            StageCollectible[] collectibles = stageRoot.GetComponentsInChildren<StageCollectible>(false);
            for (int i = 0; i < collectibles.Length; i++)
            {
                if (collectibles[i] != null && collectibles[i].ObjectId == objectId)
                {
                    return collectibles[i];
                }
            }
            return null;
        }

        public bool TryGetStageFallBoundaryY(out float boundaryY)
        {
            boundaryY = stageFallBoundaryY;
            return hasStageFallBoundary;
        }

        public void SetRuntimeSpawnPosition(Vector2 position)
        {
            stageCameraBounds.Invalidate();
            if (spawnPoint == null) return;
            spawnPoint.position = new Vector3(position.x, position.y, spawnPoint.position.z);
        }

        internal bool TryGetGameplayCameraBottom(out float bottom)
        {
            bottom = 0f;
            // These stages use their original camera framing and authored arenas.
            switch (CurrentStageData?.id)
            {
                case null:
                case "title-playground":
                case "4-3":
                case "7-1":
                case "8-3":
                case "11-3":
                case "11-2":
                case "14-2":
                case "15-1":
                    return false;
                default:
                    return stageCameraBounds.TryGetBottom(stageRoot, out bottom);
            }
        }

        internal bool TryGetGameplayCameraRegion(out Rect region)
        {
            region = default;
            if (CurrentStageData?.id == "11-3" && stageRoot != null)
            {
                StageMovingGauntletController gauntlet = stageRoot.GetComponent<StageMovingGauntletController>();
                Transform ride = gauntlet != null ? gauntlet.RidePlatform : null;
                if (ride != null && ride.position.y < 35.9f)
                {
                    // Frame the moving box, not the authored outer void. Once
                    // riders reach the top, ordinary group follow takes over.
                    region = Rect.MinMaxRect(ride.position.x - 12f, ride.position.y - 1f,
                        ride.position.x + 12f, ride.position.y + 1000f);
                    return true;
                }
            }
            if (!TryGetGameplayCameraBottom(out _)) return false;
            StageCameraFramingProfile.Entry profile = StageCameraFramingProfile.Find(CurrentStageData?.id);
            if (profile != null && profile.limitRegion)
            {
                region = Rect.MinMaxRect(profile.left, profile.bottom, profile.right, profile.top);
                return region.width > 0f && region.height > 0f;
            }
            return stageCameraBounds.TryGetRegion(stageRoot, out region);
        }

        internal bool TryGetGameplayCameraFloor(out float bottom, out float padding)
        {
            bottom = 0f; padding = 1.4f;
            if (CurrentStageData?.id == "11-3" && stageRoot != null)
            {
                StageMovingGauntletController gauntlet = stageRoot.GetComponent<StageMovingGauntletController>();
                if (gauntlet != null && gauntlet.RidePlatform != null)
                {
                    padding = 1.5f;
                    bottom = gauntlet.RidePlatform.position.y + .5f - padding;
                    return true;
                }
            }
            StageCameraFramingProfile.Entry profile = StageCameraFramingProfile.Find(CurrentStageData?.id);
            if (profile == null || !profile.limitFloor) return false;
            padding = Mathf.Max(.8f, profile.floorPadding);
            bottom = profile.floorY - padding;
            return true;
        }

        public void ShowFallbackStage()
        {
            if (!fallbackSpawnCaptured && spawnPoint != null)
            {
                fallbackSpawnPosition = spawnPoint.position;
                fallbackSpawnCaptured = true;
            }
            CurrentStageData = null;
            ResetStageFallBoundary();
            ClearStageRoot();
            StageBackgroundAppearance.Reset();
            if (fallbackStageRoot != null)
            {
                fallbackStageRoot.SetActive(true);
            }
            if (spawnPoint != null && fallbackSpawnCaptured)
            {
                spawnPoint.position = fallbackSpawnPosition;
            }
        }

        public void ShowTitlePlayground()
        {
            EnsureReferences();
            var objects = new List<StageObjectData>();
            AddTitleObject(objects, StageObjectType.Platform, new Vector2(0, -4.5f), new Vector2(16f, .5f));
            AddTitleObject(objects, StageObjectType.Platform, new Vector2(4.1f, .75f), new Vector2(5.6f, .4f));
            AddTitleObject(objects, StageObjectType.Platform, new Vector2(-4.9f, -.75f), new Vector2(2.15f, .35f));
            AddTitleObject(objects, StageObjectType.WoodBox, new Vector2(2.4f, -3.69f), new Vector2(1.1f, 1.1f));
            AddTitleObject(objects, StageObjectType.WoodBox, new Vector2(3.3f, 1.5f), new Vector2(1.1f, 1.1f));
            AddTitleObject(objects, StageObjectType.JumpPad, new Vector2(6.35f, -3.94f), new Vector2(1.45f, .62f), 23f);
            AddTitleDecoration(objects, StageObjectType.BackgroundMountain, new Vector2(.9f, -1.7f), new Vector2(9.5f, 6f), true);
            AddTitleDecoration(objects, StageObjectType.BackgroundCloud, new Vector2(-3.2f, 5.2f), new Vector2(2.7f, 1.3f), true);
            AddTitleDecoration(objects, StageObjectType.BackgroundCloud, new Vector2(5.7f, 4.65f), new Vector2(2f, .9f), true);
            AddTitleDecoration(objects, StageObjectType.BackgroundGrass, new Vector2(-7.2f, -4.23f), new Vector2(.9f,.5f));
            AddTitleDecoration(objects, StageObjectType.BackgroundFlower, new Vector2(-6.6f, -4.23f), new Vector2(.6f,.8f));
            AddTitleDecoration(objects, StageObjectType.BackgroundGrass, new Vector2(4.7f, -4.23f), new Vector2(.9f,.5f));
            AddTitleDecoration(objects, StageObjectType.BackgroundFlower, new Vector2(6.5f, .98f), new Vector2(.5f,.75f));
            AddTitleDecoration(objects, StageObjectType.BackgroundStar, new Vector2(-4.9f, .55f), new Vector2(1f,1f));
            LoadStage(new StageData { id = "title-playground", displayName = "Title Playground",
                backgroundColorHex = "#FBF8EDFF", objects = objects.ToArray() });
            foreach (StageEditorObject item in stageRoot.GetComponentsInChildren<StageEditorObject>())
                if (item.type == StageObjectType.Platform)
                    TitleCrayonSurface.Attach(item, Resources.Load<TitleCrayonSurfaceProfile>("UI/TitleRenewal/TitleMeadow"));
            // Invisible boundaries keep the toys out of the menu without another camera/RT.
            AddTitleBoundary(new Vector2(-8.15f, 1f), new Vector2(.3f, 12f));
            AddTitleBoundary(new Vector2(8.15f, 1f), new Vector2(.3f, 12f));
            AddTitleBoundary(new Vector2(0, 7.2f), new Vector2(17f, .3f));
            // Animate the existing star art and use a separate nonpersistent practice trigger.
            foreach (StageEditorObject item in stageRoot.GetComponentsInChildren<StageEditorObject>())
                if (item.type == StageObjectType.BackgroundStar)
                {
                    var target = item.gameObject.AddComponent<TitlePlaygroundTarget>();
                    var hit = item.gameObject.AddComponent<CircleCollider2D>(); hit.radius = .48f; hit.isTrigger = true;
                }
            var director = new GameObject("Title attract-mode director");
            director.transform.SetParent(stageRoot, false);
            director.AddComponent<TitlePlaygroundDirector>();
            if (spawnPoint != null) spawnPoint.position = new Vector3(-1.7f, -2.5f, spawnPoint.position.z);
        }
        private void AddTitleBoundary(Vector2 position, Vector2 size)
        {
            var wall = new GameObject("Title invisible boundary"); wall.transform.SetParent(stageRoot, false);
            wall.transform.position = position;
            wall.layer = LayerMask.NameToLayer("Ground");
            var collider = wall.AddComponent<BoxCollider2D>(); collider.size = size;
        }

        private static void AddTitleRoomFrame(List<StageObjectData> objects)
        {
            const float roomWidth = 28f;
            const float terrainThickness = 0.55f;
            const float floorY = -0.2f;
            const float ceilingY = 6.75f;

            float outerBottom = floorY - terrainThickness * 0.5f;
            float outerTop = ceilingY + terrainThickness * 0.5f;
            float wallX = roomWidth * 0.5f - terrainThickness * 0.5f;
            float wallHeight = outerTop - outerBottom;
            float wallY = (outerTop + outerBottom) * 0.5f;

            StageObjectData frame = StageObjectFactory.CreateDefaultData(StageObjectType.Platform, Vector2.zero);
            frame.objectId = $"title-playground-{objects.Count:D2}-RoomFrame";
            frame.size = new Vector2(roomWidth, wallHeight);
            frame.connectedRects = new[]
            {
                new StageRectPartData { position = new Vector2(0f, floorY), size = new Vector2(roomWidth, terrainThickness) },
                new StageRectPartData { position = new Vector2(0f, ceilingY), size = new Vector2(roomWidth, terrainThickness) },
                new StageRectPartData { position = new Vector2(-wallX, wallY), size = new Vector2(terrainThickness, wallHeight) },
                new StageRectPartData { position = new Vector2(wallX, wallY), size = new Vector2(terrainThickness, wallHeight) }
            };
            objects.Add(frame);
        }

        private static void AddTitlePlaygroundDecorations(List<StageObjectData> objects)
        {
            const float floorPlantY = 0.06f;
            const float leftShelfPlantY = 1.675f;
            const float rightShelfPlantY = 2.375f;
            const float oneWayPlantY = 4.775f;

            // Soft scenery stays well behind the playable objects so the title
            // room feels illustrated without making its toys hard to read.
            AddTitleDecoration(objects, StageObjectType.BackgroundTree, new Vector2(-11.6f, 1.75f), new Vector2(3.1f, 3.5f), true);
            AddTitleDecoration(objects, StageObjectType.BackgroundMountain, new Vector2(-5.8f, 1.45f), new Vector2(6f, 2.6f), true);
            AddTitleDecoration(objects, StageObjectType.BackgroundMountain, new Vector2(-0.2f, 1.2f), new Vector2(5.1f, 2.2f), true);
            AddTitleDecoration(objects, StageObjectType.BackgroundMountain, new Vector2(5.1f, 1.4f), new Vector2(5.8f, 2.5f), true);
            AddTitleDecoration(objects, StageObjectType.BackgroundCloud, new Vector2(-6.4f, 4.9f), new Vector2(2.7f, 1.25f), true);
            AddTitleDecoration(objects, StageObjectType.BackgroundCloud, new Vector2(0.8f, 5.25f), new Vector2(1.8f, 0.85f), true);
            AddTitleDecoration(objects, StageObjectType.BackgroundCloud, new Vector2(5.9f, 4.75f), new Vector2(2.35f, 1.1f), true);

            // Plants sit just above the floor and shelves. Deliberately vary
            // their species and size instead of repeating a uniform border.
            AddTitleDecoration(objects, StageObjectType.BackgroundGrass, new Vector2(-12.65f, floorPlantY), new Vector2(1.15f, 0.58f));
            AddTitleDecoration(objects, StageObjectType.BackgroundBush, new Vector2(-11.25f, floorPlantY), new Vector2(1.35f, 0.9f));
            AddTitleDecoration(objects, StageObjectType.BackgroundFlower, new Vector2(-7.1f, floorPlantY), new Vector2(0.55f, 0.72f));
            AddTitleDecoration(objects, StageObjectType.BackgroundGrass, new Vector2(-6.35f, floorPlantY), new Vector2(1.05f, 0.52f));
            AddTitleDecoration(objects, StageObjectType.BackgroundTulip, new Vector2(-1.95f, floorPlantY), new Vector2(0.55f, 0.72f));
            AddTitleDecoration(objects, StageObjectType.BackgroundGrass, new Vector2(3.15f, floorPlantY), new Vector2(1.15f, 0.54f));
            AddTitleDecoration(objects, StageObjectType.BackgroundSunflower, new Vector2(3.9f, floorPlantY), new Vector2(0.68f, 0.86f));
            AddTitleDecoration(objects, StageObjectType.BackgroundMushroom, new Vector2(7.7f, floorPlantY), new Vector2(0.65f, 0.58f));
            AddTitleDecoration(objects, StageObjectType.BackgroundGrass, new Vector2(9.45f, floorPlantY), new Vector2(1.05f, 0.52f));
            AddTitleDecoration(objects, StageObjectType.BackgroundFlower, new Vector2(12.55f, floorPlantY), new Vector2(0.55f, 0.72f));

            AddTitleDecoration(objects, StageObjectType.BackgroundGrass, new Vector2(-10.6f, leftShelfPlantY), new Vector2(0.9f, 0.46f));
            AddTitleDecoration(objects, StageObjectType.BackgroundFlower, new Vector2(-6.7f, leftShelfPlantY), new Vector2(0.48f, 0.65f));
            AddTitleDecoration(objects, StageObjectType.BackgroundGrass, new Vector2(2.2f, oneWayPlantY), new Vector2(0.8f, 0.42f));
            AddTitleDecoration(objects, StageObjectType.BackgroundGrass, new Vector2(6.35f, rightShelfPlantY), new Vector2(0.85f, 0.44f));
            AddTitleDecoration(objects, StageObjectType.BackgroundFlower, new Vector2(10.35f, rightShelfPlantY), new Vector2(0.5f, 0.66f));
        }

        private static void AddTitleDecoration(
            List<StageObjectData> objects,
            StageObjectType type,
            Vector2 position,
            Vector2 size,
            bool distant = false)
        {
            StageObjectData data = StageObjectFactory.CreateDefaultData(type, position);
            string layer = distant ? "distant" : "flora";
            data.objectId = $"title-playground-{layer}-{objects.Count:D2}-{type}";
            data.size = size;
            objects.Add(data);
        }

        private static void AddTitleObject(
            List<StageObjectData> objects,
            StageObjectType type,
            Vector2 position,
            Vector2 size,
            float actionStrength = -1f,
            float maximumLiveEnemies = -1f)
        {
            StageObjectData data = StageObjectFactory.CreateDefaultData(type, position);
            data.objectId = $"title-playground-{objects.Count:D2}-{type}";
            data.size = size;
            if (actionStrength >= 0f)
            {
                data.actionStrength = actionStrength;
            }
            if (type == StageObjectType.EnemyDropper && maximumLiveEnemies > 0f)
            {
                // StageEnemyDropper reserves movementSpeed as its authored
                // simultaneous-enemy cap. Keep the title playground light.
                data.movementSpeed = maximumLiveEnemies;
            }
            objects.Add(data);
        }

        public void HideStages()
        {
            CurrentStageData = null;
            ResetStageFallBoundary();
            ClearStageRoot();
            StageBackgroundAppearance.Reset();
            if (fallbackStageRoot != null)
            {
                fallbackStageRoot.SetActive(false);
            }
        }

        public bool LoadStage(string stageId)
        {
            if (string.IsNullOrEmpty(stageId))
            {
                return false;
            }

            if (!DemoAccessPolicy.IsStageAllowed(stageId))
            {
                Debug.LogWarning($"Demo build rejected unavailable stage: {stageId}");
                return false;
            }

            TextAsset asset = Resources.Load<TextAsset>($"Stages/{stageId}");
            if (asset == null)
            {
                Debug.LogWarning($"Stage JSON not found: Resources/Stages/{stageId}. Falling back to debug stage.");
                ShowFallbackStage();
                return false;
            }

            StageData data = JsonUtility.FromJson<StageData>(asset.text);
            if (data == null)
            {
                ShowFallbackStage();
                return false;
            }

            LoadStage(data);
            return true;
        }

        public void LoadStage(StageData data)
        {
            if (stageRoot != null && !stageRoot.gameObject.activeSelf)
            {
                stageRoot.gameObject.SetActive(true);
            }
            if (data == null)
            {
                return;
            }

            if (DemoAccessPolicy.IsDemoBuild
                && data.id != "title-playground"
                && !DemoAccessPolicy.IsStageAllowed(data.id))
            {
                Debug.LogWarning($"Demo build rejected unavailable stage data: {data.id}");
                return;
            }

            EnsureReferences();
            if (data.id == "9-2")
            {
                List<StageObjectData> expandedObjects = new List<StageObjectData>(data.objects ?? System.Array.Empty<StageObjectData>());
                PopulateStage92CoinField(expandedObjects);
                data.objects = expandedObjects.ToArray();
            }
            StagePoseTowerRandomizer.Prepare(data);
            CurrentStageData = data;
            StageObjectData[] runtimeObjects = BuildRuntimeStageObjects(data);
            RefreshStageFallBoundary(runtimeObjects);
            ClearStageRoot();
            objectFactory.ConfigureStageVisualTheme(data.id, stageRoot);
            StageBackgroundAppearance.Apply(StageBackgroundAppearance.Parse(data.backgroundColorHex));
            if (fallbackStageRoot != null)
            {
                fallbackStageRoot.SetActive(false);
            }

            objectFactory.FitSeparateBridges(runtimeObjects);

            int playerCount = GetCurrentStagePlayerCount();
            HashSet<string> enabledBombDroppers = BuildPlayerScaledBombDropperIds(data, playerCount);

            for (int i = 0; i < runtimeObjects.Length; i++)
            {
                StageObjectData obj = runtimeObjects[i];
                if (obj == null)
                {
                    continue;
                }

                if (data.id == "14-1" && !string.IsNullOrEmpty(obj.objectId)
                    && obj.objectId.StartsWith("14-3-layout-", System.StringComparison.Ordinal))
                {
                    // These records are editable layout definitions consumed by
                    // StageLaserRelayController, not ordinary runtime objects.
                    continue;
                }

                if (data.id == "14-2" && !string.IsNullOrEmpty(obj.objectId)
                    && obj.objectId.StartsWith("14-1-layout-", System.StringComparison.Ordinal))
                {
                    // Editor-only preview records. The survival controller builds
                    // the synchronized moving seesaw at runtime.
                    continue;
                }

                if (enabledBombDroppers != null
                    && obj.type == StageObjectType.BombDropper
                    && !enabledBombDroppers.Contains(obj.objectId))
                {
                    continue;
                }

                if (obj.type == StageObjectType.Spawn)
                {
                    if (spawnPoint != null)
                    {
                        spawnPoint.position = obj.position;
                    }
                    objectFactory.Create(obj, stageRoot);
                    continue;
                }

                GameObject created = objectFactory.Create(obj, stageRoot);
            }

            objectFactory.RefreshBridgeConnectionVisuals(runtimeObjects, stageRoot);
            objectFactory.CreateCaveStageBackdrop(data.id, runtimeObjects, stageRoot);
            objectFactory.CreateUnderwaterStageBackdrop(data.id, runtimeObjects, stageRoot);
            objectFactory.CreateNightCityStageBackdrop(data.id, runtimeObjects, stageRoot);
            objectFactory.CreateFactoryStageBackdrop(data.id, runtimeObjects, stageRoot);
            objectFactory.CreateSpaceStageBackdrop(data.id, runtimeObjects, stageRoot);
            objectFactory.CreateSnowfieldStageBackdrop(data.id, runtimeObjects, stageRoot);
            objectFactory.CreateAmusementParkStageBackdrop(data.id, runtimeObjects, stageRoot);
            objectFactory.CreateCompetitionArenaStageBackdrop(data.id, runtimeObjects, stageRoot);
            objectFactory.CreateNatureStageAmbience(data.id, runtimeObjects, stageRoot);
            AddNatureStageVines(data.id, runtimeObjects);

            if (data.id == "6-3") ConfigureBazookaSkywayJumpPads(runtimeObjects);
            ConfigureStageGimmicks(data);
            if (data.id == "1-1" && Application.isPlaying) BridgeTutorialDisplay.Install(stageRoot);
            if(StageArtRollout.Includes(data.id))StartCoroutine(FinalizeStageArt(data,runtimeObjects));
            stageCameraBounds.Invalidate();
            StageCameraBottomLimit.Bind(Camera.main, this);
        }

        private System.Collections.IEnumerator FinalizeStageArt(StageData data,StageObjectData[] objects)
        {
            // Procedural challenges replace their initial children in Start.
            // Install the visual owner only after that replacement has finished.
            yield return null;yield return null;
            while(CurrentStageData==data && stageRoot!=null && !stageRoot.gameObject.activeInHierarchy)yield return null;
            if(CurrentStageData==data && stageRoot!=null && stageRoot.gameObject.activeInHierarchy)
            {
                StageArtRollout.ApplyProceduralTerrain(data.id,stageRoot);
                Stage11ArtDirector.Install(stageRoot,objects,data.id);
            }
        }

        private void ConfigureBazookaSkywayJumpPads(StageObjectData[] stageObjects)
        {
            StageObjectData roof = System.Array.Find(stageObjects, item => item?.objectId == "6-1_ceiling_spikes");
            foreach (JumpPad pad in stageRoot.GetComponentsInChildren<JumpPad>())
            {
                // The pads already have the intended launch strength. Use the
                // same rules for added pads whose IDs come from the editor.
                pad.ConfigureBirdMultiplier(1f);
                if (roof != null)
                    pad.ConfigureCeilingLimit(roof.position.y - roof.size.y * 0.5f, 0.45f);
            }
        }

        private static StageObjectData[] BuildRuntimeStageObjects(StageData data)
        {
            if (data == null || (data.id != "1-1" && data.id != "2-1" && data.id != "3-1"))
            {
                return data != null && data.objects != null ? data.objects : new StageObjectData[0];
            }

            List<StageObjectData> objects = data.objects != null
                ? new List<StageObjectData>(data.objects)
                : new List<StageObjectData>();
            if (data.id == "3-1")
            {
                PopulateStage31CoopCourse(objects);
            }

            bool hasNatureDecoration = false;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] != null
                    && !string.IsNullOrEmpty(objects[i].objectId)
                    && objects[i].objectId.StartsWith("nature-", System.StringComparison.Ordinal))
                {
                    hasNatureDecoration = true;
                    break;
                }
            }

            if (!hasNatureDecoration && data.id == "1-1")
            {
                AppendStage11Nature(objects);
            }
            else if (!hasNatureDecoration && data.id == "2-1")
            {
                AppendStage21Nature(objects);
            }
            else if (!hasNatureDecoration)
            {
                AppendStage31Nature(objects);
            }
            return objects.ToArray();
        }

        public static void PopulateStage31CoopCourse(List<StageObjectData> objects)
        {
            const string coursePrefix = "3-1-coop-";
            bool hasSavedCourse = false;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] != null
                    && !string.IsNullOrEmpty(objects[i].objectId)
                    && objects[i].objectId.StartsWith(coursePrefix, System.StringComparison.Ordinal))
                {
                    hasSavedCourse = true;
                    break;
                }
            }
            if (hasSavedCourse)
            {
                // Keep authored placements, but repair the exact seams that
                // make up the 3-1 outer frame. Runtime-editor connected rects
                // can otherwise preserve an older edge even after the visible
                // object's center/size was changed.
                NormalizeStage31FrameSeams(objects);
                return;
            }

            // Keep the existing descent down to the former jump-pad room, then
            // discard that room and every older floor below it.  The replacement
            // course travels to the right from the same arrival height.
            for (int i = objects.Count - 1; i >= 0; i--)
            {
                StageObjectData item = objects[i];
                if (item == null
                    || item.type == StageObjectType.StageBoundary
                    || item.position.y <= -33.5f)
                {
                    objects.RemoveAt(i);
                }
            }

            AddStage31Object(objects, coursePrefix + "boundary", StageObjectType.StageBoundary,
                new Vector2(65f, -11f), new Vector2(166f, 88f));

            // Redraw/rest area at the entrance to the new horizontal route.
            AddStage31Object(objects, coursePrefix + "start-floor", StageObjectType.Platform,
                new Vector2(4f, -40.5f), new Vector2(18f, 1.25f));
            AddStage31Object(objects, coursePrefix + "redraw", StageObjectType.RedrawZone,
                new Vector2(4f, -38.65f), new Vector2(16.5f, 2.5f));

            // Section 1: the bird is thrown to this high ledge and switches on
            // the valley wind.  The broad landing bank also gives it enough
            // height and runway to glide back to the left bank.
            AddStage31Object(objects, coursePrefix + "bank-one-right", StageObjectType.Platform,
                new Vector2(45.5f, -40.5f), new Vector2(18f, 1.25f));
            AddStage31Object(objects, coursePrefix + "bird-button-ledge", StageObjectType.Platform,
                new Vector2(42f, -31.5f), new Vector2(9f, 0.8f));
            AddStage31Object(objects, coursePrefix + "bird-button", StageObjectType.Button,
                new Vector2(44f, -30.75f), new Vector2(2.2f, 1.15f));
            StageObjectData valleyWind = AddStage31Object(objects, coursePrefix + "valley-wind",
                StageObjectType.UpdraftZone, new Vector2(25f, -32.5f), new Vector2(7.5f, 16f));
            valleyWind.actionStrength = 3.8f;
            AddStage31Object(objects, coursePrefix + "section-one-gate", StageObjectType.Door,
                new Vector2(56f, -36.5f), new Vector2(1.6f, 15f));

            // Section 2: the human remains in the lower control lane while the
            // bird crosses the three alternating wind columns overhead.
            AddStage31Object(objects, coursePrefix + "control-floor", StageObjectType.Platform,
                new Vector2(91.5f, -44f), new Vector2(71f, 1.25f));
            AddStage31Object(objects, coursePrefix + "air-start", StageObjectType.Platform,
                new Vector2(64f, -34f), new Vector2(11f, 0.8f));
            AddStage31Object(objects, coursePrefix + "blue-button", StageObjectType.Button,
                new Vector2(61.5f, -42.995f), new Vector2(2.2f, 1.15f));
            AddStage31Object(objects, coursePrefix + "red-button", StageObjectType.Button,
                new Vector2(65.5f, -42.995f), new Vector2(2.2f, 1.15f));
            AddStage31Object(objects, coursePrefix + "green-button", StageObjectType.Button,
                new Vector2(69.5f, -42.995f), new Vector2(2.2f, 1.15f));

            Vector2[] windPositions =
            {
                new Vector2(74f, -35.5f),
                new Vector2(94f, -32.5f),
                new Vector2(114f, -29.5f)
            };
            for (int i = 0; i < windPositions.Length; i++)
            {
                StageObjectData wind = AddStage31Object(objects, coursePrefix + "relay-wind-" + (i + 1),
                    StageObjectType.UpdraftZone, windPositions[i], new Vector2(6f, 15f));
                wind.actionStrength = 3.6f;
            }

            AddStage31Object(objects, coursePrefix + "obstacle-a", StageObjectType.Platform,
                new Vector2(84f, -29f), new Vector2(7f, 0.75f));
            AddStage31Object(objects, coursePrefix + "spike-a", StageObjectType.Spike,
                new Vector2(84f, -29.85f), new Vector2(5.5f, 1.25f), 180f);
            AddStage31Object(objects, coursePrefix + "obstacle-b", StageObjectType.Platform,
                new Vector2(103f, -36.5f), new Vector2(7f, 0.75f));
            AddStage31Object(objects, coursePrefix + "spike-b", StageObjectType.Spike,
                new Vector2(103f, -35.65f), new Vector2(5.5f, 1.25f));
            AddStage31Object(objects, coursePrefix + "obstacle-c", StageObjectType.Platform,
                new Vector2(119f, -25.5f), new Vector2(7f, 0.75f));
            AddStage31Object(objects, coursePrefix + "spike-c", StageObjectType.Spike,
                new Vector2(119f, -26.35f), new Vector2(5.5f, 1.25f), 180f);

            AddStage31Object(objects, coursePrefix + "bird-goal-ledge", StageObjectType.Platform,
                new Vector2(125f, -22.5f), new Vector2(10f, 0.8f));
            AddStage31Object(objects, coursePrefix + "bird-goal-button", StageObjectType.Button,
                new Vector2(126.5f, -21.75f), new Vector2(2.2f, 1.15f));
            AddStage31Object(objects, coursePrefix + "human-door", StageObjectType.Door,
                new Vector2(122f, -36.5f), new Vector2(1.6f, 15f));
            AddStage31Object(objects, coursePrefix + "finish-floor", StageObjectType.Platform,
                new Vector2(137.125f, -44f), new Vector2(20.25f, 1.25f));
            AddStage31Object(objects, coursePrefix + "goal", StageObjectType.Goal,
                new Vector2(144f, -44f + 1.25f * 0.5f + 3.5f * 0.5f), new Vector2(2.5f, 3.5f));
            NormalizeStage31FrameSeams(objects);
        }

        internal static void NormalizeStage31FrameSeams(List<StageObjectData> objects)
        {
            SetStage31Rect(objects, "Platform_Start", new Vector2(-10.375f, 18.725f),
                new Vector2(18.75f, 0.45f));
            SetStage31Rect(objects, "obj_57b5b7d7369b4f66", new Vector2(-4.875f, -17f),
                new Vector2(29.75f, 0.45f));
            SetStage31Rect(objects, "obj_b2c0a6c674ed464e", new Vector2(28.875f, -17f),
                new Vector2(17.75f, 0.45f));
            // Floor 67 (obj_c868...) is intentionally editable. Its left edge
            // controls the entrance gap into this spike section, so never
            // replace its saved position/width with an old full-width seam.
            SetStage31Rect(objects, "3-1-coop-start-floor", new Vector2(-6f, -40.925f),
                new Vector2(27.5f, 1.25f));
            SetStage31Rect(objects, "3-1-coop-control-floor", new Vector2(90.75f, -44f),
                new Vector2(72.5f, 1.25f));
            SetStage31Rect(objects, "3-1-coop-finish-floor", new Vector2(137.125f, -44f),
                new Vector2(20.25f, 1.25f));

            AlignStage31SpikeRow(objects, -16.025f, -20f, 15f, -19.75f, 10f, -16.025f);
            AlignStage31SpikeRow(objects, -16.025f, 15f, 40f, 20f, 37.75f, -16.025f);
            // Keep the left side intentionally open: this is the route used to
            // enter from below the updraft room. Only the supporting floor
            // reaches the boundary wall.
            AlignStage31SpikeRow(objects, -27f, -25f, 40f, -2.6f, 37.75f, -27f);
        }

        internal static bool IsStage31FrameSeamObject(string objectId)
        {
            return objectId == "Platform_Start"
                || objectId == "obj_57b5b7d7369b4f66"
                || objectId == "obj_b2c0a6c674ed464e"
                || objectId == "3-1-coop-start-floor"
                || objectId == "3-1-coop-control-floor"
                || objectId == "3-1-coop-finish-floor";
        }

        private static void SetStage31Rect(
            List<StageObjectData> objects,
            string objectId,
            Vector2 position,
            Vector2 size)
        {
            for (int i = 0; i < objects.Count; i++)
            {
                StageObjectData item = objects[i];
                if (item == null || item.objectId != objectId) continue;
                item.position = position;
                item.size = size;
                item.rotation = 0f;
                item.pathPoints = System.Array.Empty<Vector2>();
                item.connectedRects = System.Array.Empty<StageRectPartData>();
                return;
            }
        }

        private static void AlignStage31SpikeRow(
            List<StageObjectData> objects,
            float sourceY,
            float sourceMinX,
            float sourceMaxX,
            float left,
            float right,
            float alignedY)
        {
            List<StageObjectData> row = new List<StageObjectData>();
            for (int i = 0; i < objects.Count; i++)
            {
                StageObjectData item = objects[i];
                if (item == null || item.type != StageObjectType.Spike
                    || Mathf.Abs(item.rotation) > 0.5f
                    || Mathf.Abs(item.position.y - sourceY) > 0.6f
                    || item.position.x < sourceMinX || item.position.x >= sourceMaxX)
                {
                    continue;
                }
                row.Add(item);
            }
            row.Sort((a, b) => a.position.x.CompareTo(b.position.x));
            if (row.Count == 0) return;

            float width = (right - left) / row.Count;
            for (int i = 0; i < row.Count; i++)
            {
                row[i].position = new Vector2(left + (i + 0.5f) * width, alignedY);
                row[i].size = new Vector2(width, 1.5f);
                row[i].connectedRects = System.Array.Empty<StageRectPartData>();
            }
        }

        private static StageObjectData AddStage31Object(
            List<StageObjectData> objects,
            string objectId,
            StageObjectType type,
            Vector2 position,
            Vector2 size,
            float rotation = 0f)
        {
            StageObjectData item = StageObjectFactory.CreateDefaultData(type, position);
            item.objectId = objectId;
            item.size = size;
            item.rotation = rotation;
            item.keepSeparate = true;
            objects.Add(item);
            return item;
        }

        private static void AppendStage11Nature(List<StageObjectData> objects)
        {
            AddNatureDecoration(objects, "1-1", "mountain-a", StageObjectType.BackgroundMountain, new Vector2(-2f, 1.1f), new Vector2(7.5f, 3.2f), true);
            AddNatureDecoration(objects, "1-1", "mountain-b", StageObjectType.BackgroundMountain, new Vector2(10.5f, 1.35f), new Vector2(7f, 3f), true);
            AddNatureDecoration(objects, "1-1", "mountain-c", StageObjectType.BackgroundMountain, new Vector2(31f, 8.1f), new Vector2(8f, 3.5f), true);
            AddNatureDecoration(objects, "1-1", "mountain-d", StageObjectType.BackgroundMountain, new Vector2(49.5f, 14.3f), new Vector2(8.5f, 3.7f), true);
            AddNatureDecoration(objects, "1-1", "tree-a", StageObjectType.BackgroundTree, new Vector2(31.5f, 7.8f), new Vector2(4.1f, 4.8f), true);
            AddNatureDecoration(objects, "1-1", "tree-b", StageObjectType.BackgroundTree, new Vector2(57f, 14.4f), new Vector2(3.8f, 4.5f), true);

            AddNatureDecoration(objects, "1-1", "grass-01", StageObjectType.BackgroundGrass, new Vector2(-8.35f, -0.615f), new Vector2(1.15f, 0.58f));
            AddNatureDecoration(objects, "1-1", "bush-01", StageObjectType.BackgroundBush, new Vector2(-4.2f, -0.615f), new Vector2(1.35f, 0.9f));
            AddNatureDecoration(objects, "1-1", "flower-01", StageObjectType.BackgroundFlower, new Vector2(2.75f, -0.615f), new Vector2(0.55f, 0.72f));
            AddNatureDecoration(objects, "1-1", "grass-03", StageObjectType.BackgroundGrass, new Vector2(11.4f, -0.315f), new Vector2(1.05f, 0.52f));
            AddNatureDecoration(objects, "1-1", "mushroom-01", StageObjectType.BackgroundMushroom, new Vector2(15.05f, -0.315f), new Vector2(0.62f, 0.56f));
            AddNatureDecoration(objects, "1-1", "grass-04", StageObjectType.BackgroundGrass, new Vector2(22f, 12.485f), new Vector2(0.95f, 0.48f));
            AddNatureDecoration(objects, "1-1", "flower-02", StageObjectType.BackgroundSunflower, new Vector2(25.6f, 12.485f), new Vector2(0.62f, 0.82f));
            AddNatureDecoration(objects, "1-1", "grass-05", StageObjectType.BackgroundGrass, new Vector2(7.8f, 18.985f), new Vector2(1.05f, 0.52f));
            AddNatureDecoration(objects, "1-1", "bush-02", StageObjectType.BackgroundBush, new Vector2(27f, 5.985f), new Vector2(1.2f, 0.78f));
            AddNatureDecoration(objects, "1-1", "flower-03", StageObjectType.BackgroundFlower, new Vector2(35.2f, 5.985f), new Vector2(0.52f, 0.7f));
            AddNatureDecoration(objects, "1-1", "grass-06", StageObjectType.BackgroundGrass, new Vector2(47.2f, 12.285f), new Vector2(1.05f, 0.52f));
            AddNatureDecoration(objects, "1-1", "flower-04", StageObjectType.BackgroundTulip, new Vector2(58f, 12.285f), new Vector2(0.52f, 0.72f));
            AddNatureDecoration(objects, "1-1", "grass-07", StageObjectType.BackgroundGrass, new Vector2(9.6f, 28.485f), new Vector2(1.1f, 0.55f));
        }

        private static void AppendStage21Nature(List<StageObjectData> objects)
        {
            float[] mountainX = { 6f, 30f, 55f, 82f, 108f };
            for (int i = 0; i < mountainX.Length; i++)
            {
                AddNatureDecoration(objects, "2-1", "mountain-" + i, StageObjectType.BackgroundMountain, new Vector2(mountainX[i], 2.2f + (i % 2) * 0.6f), new Vector2(9f, 3.8f), true);
            }
            AddNatureDecoration(objects, "2-1", "tree-a", StageObjectType.BackgroundTree, new Vector2(50f, 1.35f), new Vector2(3.8f, 4.4f), true);
            AddNatureDecoration(objects, "2-1", "tree-b", StageObjectType.BackgroundTree, new Vector2(76f, 1.15f), new Vector2(4f, 4.6f), true);
            AddNatureDecoration(objects, "2-1", "tree-c", StageObjectType.BackgroundTree, new Vector2(101f, 1f), new Vector2(3.8f, 4.4f), true);

            AddNatureDecoration(objects, "2-1", "grass-01", StageObjectType.BackgroundGrass, new Vector2(-8.5f, -0.56f), new Vector2(1.1f, 0.55f));
            AddNatureDecoration(objects, "2-1", "flower-01", StageObjectType.BackgroundFlower, new Vector2(-0.5f, -0.56f), new Vector2(0.52f, 0.7f));
            AddNatureDecoration(objects, "2-1", "bush-01", StageObjectType.BackgroundBush, new Vector2(14.5f, -0.57f), new Vector2(1.2f, 0.78f));
            AddNatureDecoration(objects, "2-1", "grass-02", StageObjectType.BackgroundGrass, new Vector2(20.5f, -0.57f), new Vector2(1f, 0.5f));
            AddNatureDecoration(objects, "2-1", "grass-03", StageObjectType.BackgroundGrass, new Vector2(24.7f, 0.285f), new Vector2(1.05f, 0.52f));
            AddNatureDecoration(objects, "2-1", "mushroom-01", StageObjectType.BackgroundMushroom, new Vector2(28.7f, 0.285f), new Vector2(0.62f, 0.56f));
            AddNatureDecoration(objects, "2-1", "flower-02", StageObjectType.BackgroundSunflower, new Vector2(35.2f, 0.285f), new Vector2(0.64f, 0.84f));
            AddNatureDecoration(objects, "2-1", "grass-04", StageObjectType.BackgroundGrass, new Vector2(39.8f, 0.285f), new Vector2(0.95f, 0.48f));
            AddNatureDecoration(objects, "2-1", "grass-05", StageObjectType.BackgroundGrass, new Vector2(115.5f, -2.515f), new Vector2(1.05f, 0.52f));
            AddNatureDecoration(objects, "2-1", "flower-03", StageObjectType.BackgroundTulip, new Vector2(122.5f, -2.515f), new Vector2(0.54f, 0.72f));
        }

        private static void AppendStage31Nature(List<StageObjectData> objects)
        {
            Vector2[] mountainPositions =
            {
                new Vector2(4f, 20.5f), new Vector2(29f, 14.5f), new Vector2(6f, -5f),
                new Vector2(29f, -18.5f), new Vector2(6f, -35f), new Vector2(35f, -35f),
                new Vector2(64f, -35f), new Vector2(92f, -35f), new Vector2(120f, -35f),
                new Vector2(145f, -35f)
            };
            for (int i = 0; i < mountainPositions.Length; i++)
            {
                AddNatureDecoration(objects, "3-1", "mountain-" + i, StageObjectType.BackgroundMountain, mountainPositions[i], new Vector2(8f, 3.5f), true);
            }
            AddNatureDecoration(objects, "3-1", "tree-a", StageObjectType.BackgroundTree, new Vector2(-9f, 20.5f), new Vector2(3.8f, 4.5f), true);
            AddNatureDecoration(objects, "3-1", "tree-b", StageObjectType.BackgroundTree, new Vector2(31f, 10f), new Vector2(3.8f, 4.5f), true);
            AddNatureDecoration(objects, "3-1", "tree-c", StageObjectType.BackgroundTree, new Vector2(-7f, -10f), new Vector2(3.6f, 4.2f), true);
            AddNatureDecoration(objects, "3-1", "tree-d", StageObjectType.BackgroundTree, new Vector2(52f, -35.5f), new Vector2(3.8f, 4.5f), true);
            AddNatureDecoration(objects, "3-1", "tree-e", StageObjectType.BackgroundTree, new Vector2(132f, -35.5f), new Vector2(3.8f, 4.5f), true);

            AddNatureDecoration(objects, "3-1", "grass-01", StageObjectType.BackgroundGrass, new Vector2(-10.2f, 18.94f), new Vector2(1.1f, 0.55f));
            AddNatureDecoration(objects, "3-1", "flower-01", StageObjectType.BackgroundFlower, new Vector2(-2.2f, 18.94f), new Vector2(0.52f, 0.7f));
            AddNatureDecoration(objects, "3-1", "bush-01", StageObjectType.BackgroundBush, new Vector2(9.5f, 14.43f), new Vector2(1.15f, 0.76f));
            AddNatureDecoration(objects, "3-1", "grass-02", StageObjectType.BackgroundGrass, new Vector2(13f, 14.43f), new Vector2(0.95f, 0.48f));
            AddNatureDecoration(objects, "3-1", "grass-03", StageObjectType.BackgroundGrass, new Vector2(31.5f, -2.015f), new Vector2(1.05f, 0.52f));
            AddNatureDecoration(objects, "3-1", "flower-02", StageObjectType.BackgroundTulip, new Vector2(5f, -39.81f), new Vector2(0.52f, 0.7f));
            AddNatureDecoration(objects, "3-1", "grass-04", StageObjectType.BackgroundGrass, new Vector2(48f, -39.81f), new Vector2(0.95f, 0.48f));
            AddNatureDecoration(objects, "3-1", "mushroom-01", StageObjectType.BackgroundMushroom, new Vector2(72f, -43.31f), new Vector2(0.62f, 0.56f));
            AddNatureDecoration(objects, "3-1", "grass-05", StageObjectType.BackgroundGrass, new Vector2(137f, -39.81f), new Vector2(1.05f, 0.52f));
        }

        private static void AddNatureDecoration(
            List<StageObjectData> objects,
            string stageId,
            string suffix,
            StageObjectType type,
            Vector2 position,
            Vector2 size,
            bool distant = false)
        {
            StageObjectData data = StageObjectFactory.CreateDefaultData(type, position);
            data.objectId = $"nature-{(distant ? "distant" : "flora")}-{stageId}-{suffix}";
            data.size = size;
            objects.Add(data);
        }

        private void AddNatureStageVines(string stageId, StageObjectData[] objects)
        {
            if (objectFactory == null || stageRoot == null)
            {
                return;
            }

            int seed = 20;
            if (stageId == "1-1")
            {
                AddNatureVine(new Vector2(9.2f, 23.48f), 1.65f, ref seed);
                AddNatureVine(new Vector2(7.4f, 17.98f), 1.35f, ref seed);
                AddNatureVine(new Vector2(39f, 10.28f), 1.4f, ref seed);
                AddNatureVine(new Vector2(49f, 10.28f), 1.75f, ref seed);
                AddNatureWallVine(new Vector2(15.92f, -0.22f), 6.3f, ref seed);
                AddNatureWallVine(new Vector2(24.16f, 4.65f), 4.4f, ref seed);
                AddNatureWallVine(new Vector2(37.82f, 4.3f), 4.2f, ref seed);
                AddNatureWallVine(new Vector2(41.82f, 12.5f), 5.4f, ref seed);
                AddNatureWallVine(new Vector2(0.32f, 19.2f), 3.55f, ref seed);
                AddNatureWallVine(new Vector2(46.32f, 12.5f), 5.15f, ref seed);
            }
            else if (stageId == "2-1")
            {
                float[] xs = { -7f, 18f, 43f, 67f, 93f, 117f };
                for (int i = 0; i < xs.Length; i++)
                {
                    AddNatureVine(new Vector2(xs[i], 15.7f), 1.15f + (i % 3) * 0.4f, ref seed);
                }
                AddNatureWallVine(new Vector2(38.66f, 0.45f), 5.6f, ref seed);
                AddNatureWallVine(new Vector2(40.62f, -4.25f), 2.6f, ref seed);
            }
            else if (stageId == "3-1")
            {
                AddNatureVine(new Vector2(-8f, 30.2f), 1.4f, ref seed);
                AddNatureVine(new Vector2(8f, 30.2f), 1.8f, ref seed);
                AddNatureVine(new Vector2(31f, 30.2f), 1.25f, ref seed);
                AddNatureVine(new Vector2(-9f, 18.48f), 1.2f, ref seed);
                AddNatureVine(new Vector2(30f, -2.47f), 1.55f, ref seed);
                AddNatureVine(new Vector2(55f, -24f), 1.45f, ref seed);
                AddNatureWallVine(new Vector2(-2.84f, 13.45f), 3.8f, ref seed);
                AddNatureWallVine(new Vector2(14.16f, -1.8f), 5.7f, ref seed);
                AddNatureWallVine(new Vector2(23.34f, 4.2f), 5.8f, ref seed);
                AddNatureWallVine(new Vector2(121.2f, -40f), 3.1f, ref seed);
            }
            else if (IsAdditionalNatureStage(stageId))
            {
                AddAutomaticNatureWallVines(stageId, objects, ref seed);
                AddAutomaticNatureHangingVines(stageId, objects, ref seed);
            }
        }

        private void AddAutomaticNatureWallVines(
            string stageId,
            StageObjectData[] objects,
            ref int seed)
        {
            if (objects == null || objects.Length == 0)
            {
                return;
            }

            HashSet<string> dynamicTargets = new HashSet<string>();
            for (int i = 0; i < objects.Length; i++)
            {
                StageObjectData source = objects[i];
                if (source != null && !string.IsNullOrEmpty(source.linkTargetId))
                {
                    dynamicTargets.Add(source.linkTargetId);
                }
            }

            List<StageObjectData> candidates = new List<StageObjectData>();
            StageObjectData boundary = null;
            for (int i = 0; i < objects.Length; i++)
            {
                StageObjectData data = objects[i];
                if (data == null)
                {
                    continue;
                }

                if (data.type == StageObjectType.StageBoundary)
                {
                    boundary = data;
                    continue;
                }

                if ((data.type != StageObjectType.Platform
                        && data.type != StageObjectType.Wall
                        && data.type != StageObjectType.BreakableWall
                        && data.type != StageObjectType.BulletBreakableWall)
                    || (data.pathPoints != null && data.pathPoints.Length >= 2)
                    || (data.connectedRects != null && data.connectedRects.Length > 0)
                    || (!string.IsNullOrEmpty(data.objectId) && dynamicTargets.Contains(data.objectId)))
                {
                    continue;
                }

                GetRotatedSize(data, out float worldWidth, out float worldHeight);
                if (worldHeight >= 3f && worldHeight > worldWidth * 1.45f)
                {
                    candidates.Add(data);
                }
            }

            candidates.Sort((left, right) =>
            {
                int xOrder = left.position.x.CompareTo(right.position.x);
                return xOrder != 0 ? xOrder : left.position.y.CompareTo(right.position.y);
            });

            int vineCount = Mathf.Clamp(Mathf.CeilToInt(candidates.Count * 0.6f), 0, 6);
            for (int vineIndex = 0; vineIndex < vineCount; vineIndex++)
            {
                int candidateIndex = Mathf.Clamp(
                    Mathf.RoundToInt((vineIndex + 0.5f) * candidates.Count / vineCount - 0.5f),
                    0,
                    candidates.Count - 1);
                StageObjectData wall = candidates[candidateIndex];
                GetRotatedSize(wall, out float width, out float height);
                int wallSeed = GetStableNatureSeed(stageId + ":" + wall.objectId);
                bool useRightEdge = (wallSeed & 1) != 0;
                float x = wall.position.x + (useRightEdge ? width * 0.5f - 0.14f : -width * 0.5f + 0.14f);
                float y = wall.position.y - height * 0.5f + 0.16f;
                AddNatureWallVine(
                    new Vector2(x, y),
                    Mathf.Clamp(height * 0.42f, 2.4f, 5.8f),
                    ref seed);
            }

            if (vineCount < 2 && boundary != null)
            {
                for (int boundaryVine = vineCount; boundaryVine < 2; boundaryVine++)
                {
                    bool useRightEdge = boundaryVine != 0;
                    float x = boundary.position.x
                        + (useRightEdge ? boundary.size.x * 0.5f - 0.18f : -boundary.size.x * 0.5f + 0.18f);
                    float y = boundary.position.y - boundary.size.y * 0.5f
                        + 0.75f
                        + boundaryVine * Mathf.Clamp(boundary.size.y * 0.12f, 0.5f, 1.8f);
                    AddNatureWallVine(
                        new Vector2(x, y),
                        Mathf.Clamp(boundary.size.y * (0.26f + boundaryVine * 0.035f), 2.8f, 5.4f),
                        ref seed);
                }
            }
        }

        private void AddAutomaticNatureHangingVines(
            string stageId,
            StageObjectData[] objects,
            ref int seed)
        {
            if (objects == null || objects.Length == 0)
            {
                return;
            }

            HashSet<string> dynamicTargets = new HashSet<string>();
            StageObjectData boundary = null;
            for (int objectIndex = 0; objectIndex < objects.Length; objectIndex++)
            {
                StageObjectData source = objects[objectIndex];
                if (source == null)
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(source.linkTargetId))
                {
                    dynamicTargets.Add(source.linkTargetId);
                }
                if (source.type == StageObjectType.StageBoundary)
                {
                    boundary = source;
                }
            }

            List<StageObjectData> overheadSurfaces = new List<StageObjectData>();
            for (int objectIndex = 0; objectIndex < objects.Length; objectIndex++)
            {
                StageObjectData data = objects[objectIndex];
                if (data == null
                    || (data.type != StageObjectType.Platform
                        && data.type != StageObjectType.Ceiling
                        && data.type != StageObjectType.OneWayPlatform)
                    || (data.pathPoints != null && data.pathPoints.Length >= 2)
                    || (data.connectedRects != null && data.connectedRects.Length > 0)
                    || (!string.IsNullOrEmpty(data.objectId) && dynamicTargets.Contains(data.objectId)))
                {
                    continue;
                }

                GetRotatedSize(data, out float width, out float height);
                if (width < 3.8f || width < height * 2.4f)
                {
                    continue;
                }
                if (boundary != null
                    && data.position.y - height * 0.5f < boundary.position.y - boundary.size.y * 0.5f + 1.1f)
                {
                    continue;
                }
                overheadSurfaces.Add(data);
            }

            overheadSurfaces.Sort((left, right) =>
            {
                int yOrder = right.position.y.CompareTo(left.position.y);
                return yOrder != 0 ? yOrder : left.position.x.CompareTo(right.position.x);
            });

            int hangingCount = Mathf.Clamp(Mathf.CeilToInt(overheadSurfaces.Count * 0.48f), 0, 6);
            for (int vineIndex = 0; vineIndex < hangingCount; vineIndex++)
            {
                int surfaceIndex = Mathf.Clamp(
                    Mathf.RoundToInt((vineIndex + 0.5f) * overheadSurfaces.Count / hangingCount - 0.5f),
                    0,
                    overheadSurfaces.Count - 1);
                StageObjectData surface = overheadSurfaces[surfaceIndex];
                GetRotatedSize(surface, out float width, out float height);
                int surfaceSeed = GetStableNatureSeed(stageId + ":hanging:" + surface.objectId);
                float normalizedX = 0.2f + (surfaceSeed % 601) / 1000f;
                float x = surface.position.x + Mathf.Lerp(-width * 0.5f, width * 0.5f, normalizedX);
                float y = surface.position.y - height * 0.5f - 0.02f;
                float length = 0.7f + (surfaceSeed % 7) * 0.13f;
                AddNatureVine(new Vector2(x, y), length, ref seed);
            }

            if (boundary != null)
            {
                int ceilingVines = Mathf.Max(0, 2 - hangingCount);
                for (int vineIndex = 0; vineIndex < ceilingVines; vineIndex++)
                {
                    int boundarySeed = GetStableNatureSeed(stageId + ":ceiling:" + vineIndex);
                    float t = 0.24f + vineIndex * 0.52f + ((boundarySeed % 101) - 50) * 0.0008f;
                    float x = boundary.position.x + Mathf.Lerp(-boundary.size.x * 0.5f, boundary.size.x * 0.5f, t);
                    float y = boundary.position.y + boundary.size.y * 0.5f - 0.08f;
                    AddNatureVine(new Vector2(x, y), 0.95f + vineIndex * 0.35f, ref seed);
                }
            }
        }

        private static void GetRotatedSize(StageObjectData data, out float width, out float height)
        {
            float radians = data.rotation * Mathf.Deg2Rad;
            float cosine = Mathf.Abs(Mathf.Cos(radians));
            float sine = Mathf.Abs(Mathf.Sin(radians));
            width = data.size.x * cosine + data.size.y * sine;
            height = data.size.x * sine + data.size.y * cosine;
        }

        private static bool IsAdditionalNatureStage(string stageId)
        {
            return stageId == "1-3"
                || stageId == "5-3"
                || stageId == "7-1"
                || stageId == "10-2"
                || stageId == "14-3";
        }

        private static int GetStableNatureSeed(string value)
        {
            unchecked
            {
                int hash = 17;
                if (!string.IsNullOrEmpty(value))
                {
                    for (int i = 0; i < value.Length; i++)
                    {
                        hash = hash * 31 + value[i];
                    }
                }
                return hash & 0x7fffffff;
            }
        }

        private void AddNatureVine(Vector2 anchor, float length, ref int seed)
        {
            objectFactory.AddNatureHangingVine(stageRoot, anchor, length, seed++);
        }

        private void AddNatureWallVine(Vector2 bottom, float height, ref int seed)
        {
            objectFactory.AddNatureWallVine(stageRoot, bottom, height, seed++);
        }

        private static int GetCurrentStagePlayerCount()
        {
            StageManager stageManager = Object.FindFirstObjectByType<StageManager>();
            return Mathf.Clamp(
                stageManager != null ? stageManager.GetInkBudgetPlayerCount() : 1,
                1,
                4);
        }

        private static HashSet<string> BuildPlayerScaledBombDropperIds(StageData data, int playerCount)
        {
            if (data == null || data.id != "11-3" || data.objects == null)
            {
                return null;
            }

            List<StageObjectData> droppers = new List<StageObjectData>();
            for (int i = 0; i < data.objects.Length; i++)
            {
                StageObjectData obj = data.objects[i];
                if (obj != null && obj.type == StageObjectType.BombDropper)
                {
                    droppers.Add(obj);
                }
            }
            if (droppers.Count <= 1)
            {
                return null;
            }

            int enabledCount = Mathf.Clamp(
                Mathf.CeilToInt(droppers.Count * playerCount / 4f),
                1,
                droppers.Count);

            HashSet<string> enabledIds = new HashSet<string>();
            if (enabledCount == 1)
            {
                enabledIds.Add(droppers[droppers.Count / 2].objectId);
                return enabledIds;
            }

            for (int i = 0; i < enabledCount; i++)
            {
                int sourceIndex = Mathf.RoundToInt(i * (droppers.Count - 1f) / (enabledCount - 1f));
                enabledIds.Add(droppers[sourceIndex].objectId);
            }
            return enabledIds;
        }

        private void RefreshStageFallBoundary(StageObjectData[] objects)
        {
            ResetStageFallBoundary();
            if (objects == null)
            {
                return;
            }

            for (int i = 0; i < objects.Length; i++)
            {
                StageObjectData obj = objects[i];
                if (obj == null)
                {
                    continue;
                }

                StageObjectCatalogEntry entry = StageObjectCatalog.Get(obj.type);
                if (obj.type == StageObjectType.StageBoundary
                    || entry.Kind == StageObjectKind.Decoration
                    || entry.Kind == StageObjectKind.Marker)
                {
                    continue;
                }

                float bottomY = CalculateObjectBottomY(obj);
                if (!hasStageFallBoundary || bottomY < stageFallBoundaryY)
                {
                    hasStageFallBoundary = true;
                    stageFallBoundaryY = bottomY;
                }
            }
        }

        private static float CalculateObjectBottomY(StageObjectData obj)
        {
            Quaternion rotation = Quaternion.Euler(0f, 0f, obj.rotation);
            float bottom = float.PositiveInfinity;
            if (obj.connectedRects != null && obj.connectedRects.Length > 0)
            {
                for (int i = 0; i < obj.connectedRects.Length; i++)
                {
                    StageRectPartData part = obj.connectedRects[i];
                    if (part == null)
                    {
                        continue;
                    }

                    Vector2 center = obj.position + (Vector2)(rotation * part.position);
                    bottom = Mathf.Min(bottom, center.y - CalculateVerticalExtent(part.size, obj.rotation));
                }
            }
            else if (obj.pathPoints != null && obj.pathPoints.Length >= 2)
            {
                float halfThickness = Mathf.Max(0.2f, obj.pathThickness > 0f ? obj.pathThickness : 0.5f) * 0.5f;
                for (int i = 0; i < obj.pathPoints.Length; i++)
                {
                    Vector2 point = obj.position + (Vector2)(rotation * obj.pathPoints[i]);
                    bottom = Mathf.Min(bottom, point.y - halfThickness);
                }
            }
            else
            {
                bottom = obj.position.y - CalculateVerticalExtent(obj.size, obj.rotation);
            }

            return float.IsPositiveInfinity(bottom) ? obj.position.y : bottom;
        }

        private static float CalculateVerticalExtent(Vector2 size, float rotation)
        {
            float radians = rotation * Mathf.Deg2Rad;
            return Mathf.Abs(Mathf.Sin(radians)) * Mathf.Abs(size.x) * 0.5f
                + Mathf.Abs(Mathf.Cos(radians)) * Mathf.Abs(size.y) * 0.5f;
        }

        private void ResetStageFallBoundary()
        {
            hasStageFallBoundary = false;
            stageFallBoundaryY = 0f;
        }

        private void ClearStageGimmicks()
        {
            if (stageRoot == null)
            {
                return;
            }

            StageGimmickLinkController existingLinkController = stageRoot.GetComponent<StageGimmickLinkController>();
            if (existingLinkController != null)
            {
                DestroyComponentNow(existingLinkController);
            }

            StageGimmickSyncManager existingSyncManager = stageRoot.GetComponent<StageGimmickSyncManager>();
            if (existingSyncManager != null)
            {
                DestroyComponentNow(existingSyncManager);
            }

            Stage41CoopRunController existingStage41 = stageRoot.GetComponent<Stage41CoopRunController>();
            if (existingStage41 != null)
            {
                DestroyComponentNow(existingStage41);
            }

            StageEliminationChallengeController existingSurvival = stageRoot.GetComponent<StageEliminationChallengeController>();
            if (existingSurvival != null)
            {
                DestroyComponentNow(existingSurvival);
            }

            StageBlockBreakerController existingBlockBreaker = stageRoot.GetComponent<StageBlockBreakerController>();
            if (existingBlockBreaker != null)
            {
                DestroyComponentNow(existingBlockBreaker);
            }

            StageRicochetBreakerController existingRicochet = stageRoot.GetComponent<StageRicochetBreakerController>();
            if (existingRicochet != null)
            {
                DestroyComponentNow(existingRicochet);
            }

            StageEscortController existingEscort = stageRoot.GetComponent<StageEscortController>();
            if (existingEscort != null)
            {
                DestroyComponentNow(existingEscort);
            }

            StageBossBattleController existingBossBattle = stageRoot.GetComponent<StageBossBattleController>();
            if (existingBossBattle != null)
            {
                DestroyComponentNow(existingBossBattle);
            }

            StageSpikeChaseController existingSpikeChase = stageRoot.GetComponent<StageSpikeChaseController>();
            if (existingSpikeChase != null)
            {
                DestroyComponentNow(existingSpikeChase);
            }

            StageAquariumSealController existingAquariumSeal = stageRoot.GetComponent<StageAquariumSealController>();
            if (existingAquariumSeal != null)
            {
                DestroyComponentNow(existingAquariumSeal);
            }

            StageTiltBoardController existingTiltBoard = stageRoot.GetComponent<StageTiltBoardController>();
            if (existingTiltBoard != null)
            {
                DestroyComponentNow(existingTiltBoard);
            }

            StageGrainCarryController existingGrainCarry = stageRoot.GetComponent<StageGrainCarryController>();
            if (existingGrainCarry != null)
            {
                DestroyComponentNow(existingGrainCarry);
            }

            StageTimedGoalController existingTimedGoal = stageRoot.GetComponent<StageTimedGoalController>();
            if (existingTimedGoal != null)
            {
                DestroyComponentNow(existingTimedGoal);
            }

            StageTowerDefenseController existingTowerDefense = stageRoot.GetComponent<StageTowerDefenseController>();
            if (existingTowerDefense != null)
            {
                DestroyComponentNow(existingTowerDefense);
            }

            StageSlimeMissileSurvivalController existingSlimeMissile = stageRoot.GetComponent<StageSlimeMissileSurvivalController>();
            if (existingSlimeMissile != null)
            {
                DestroyComponentNow(existingSlimeMissile);
            }

            StageGrainRainController existingGrainRain = stageRoot.GetComponent<StageGrainRainController>();
            if (existingGrainRain != null)
            {
                DestroyComponentNow(existingGrainRain);
            }

            StageIceSpeedrunController existingIceSpeedrun = stageRoot.GetComponent<StageIceSpeedrunController>();
            if (existingIceSpeedrun != null)
            {
                DestroyComponentNow(existingIceSpeedrun);
            }

            StageRicochetChallengeController existingRicochetChallenge = stageRoot.GetComponent<StageRicochetChallengeController>();
            if (existingRicochetChallenge != null)
            {
                DestroyComponentNow(existingRicochetChallenge);
            }

            StageRicochetEnemyChallengeController existingRicochetEnemy =
                stageRoot.GetComponent<StageRicochetEnemyChallengeController>();
            if (existingRicochetEnemy != null)
            {
                DestroyComponentNow(existingRicochetEnemy);
            }

            StageIcicleSeesawSurvivalController existingIcicleSeesaw =
                stageRoot.GetComponent<StageIcicleSeesawSurvivalController>();
            if (existingIcicleSeesaw != null)
            {
                DestroyComponentNow(existingIcicleSeesaw);
            }

            StageUmbrellaRainController existingUmbrellaRain =
                stageRoot.GetComponent<StageUmbrellaRainController>();
            if (existingUmbrellaRain != null)
            {
                DestroyComponentNow(existingUmbrellaRain);
            }

            StageLinkedShieldSurvivalController existingLinkedShield =
                stageRoot.GetComponent<StageLinkedShieldSurvivalController>();
            if (existingLinkedShield != null)
            {
                DestroyComponentNow(existingLinkedShield);
            }

            StageLaserRelayController existingLaserRelay = stageRoot.GetComponent<StageLaserRelayController>();
            if (existingLaserRelay != null)
            {
                DestroyComponentNow(existingLaserRelay);
            }

            StageFlyingPlatformBossController existingFlyingBoss =
                stageRoot.GetComponent<StageFlyingPlatformBossController>();
            if (existingFlyingBoss != null)
            {
                DestroyComponentNow(existingFlyingBoss);
            }

            StageSideScrollBossChaseController existingSideScrollBoss =
                stageRoot.GetComponent<StageSideScrollBossChaseController>();
            if (existingSideScrollBoss != null)
            {
                DestroyComponentNow(existingSideScrollBoss);
            }

            StageMirrorFinalBossController existingMirrorBoss =
                stageRoot.GetComponent<StageMirrorFinalBossController>();
            if (existingMirrorBoss != null)
            {
                DestroyComponentNow(existingMirrorBoss);
            }

            StageCosmicMimicBossController existingCosmicBoss =
                stageRoot.GetComponent<StageCosmicMimicBossController>();
            if (existingCosmicBoss != null)
            {
                DestroyComponentNow(existingCosmicBoss);
            }

            StageValueCoinChallengeController existingValueCoinChallenge = stageRoot.GetComponent<StageValueCoinChallengeController>();
            if (existingValueCoinChallenge != null)
            {
                DestroyComponentNow(existingValueCoinChallenge);
            }

            StageCoinRushController existingCoinRush = stageRoot.GetComponent<StageCoinRushController>();
            if (existingCoinRush != null)
            {
                DestroyComponentNow(existingCoinRush);
            }

            StageMovingCoinChallengeController existingMovingCoinChallenge =
                stageRoot.GetComponent<StageMovingCoinChallengeController>();
            if (existingMovingCoinChallenge != null)
            {
                DestroyComponentNow(existingMovingCoinChallenge);
            }

            StageHumanCircuitController existingHumanCircuit = stageRoot.GetComponent<StageHumanCircuitController>();
            if (existingHumanCircuit != null)
            {
                DestroyComponentNow(existingHumanCircuit);
            }

            StageMovingGauntletController existingMovingGauntlet =
                stageRoot.GetComponent<StageMovingGauntletController>();
            if (existingMovingGauntlet != null)
            {
                DestroyComponentNow(existingMovingGauntlet);
            }

            StageDrawnEscortChallengeController existingDrawnEscort =
                stageRoot.GetComponent<StageDrawnEscortChallengeController>();
            if (existingDrawnEscort != null)
            {
                DestroyComponentNow(existingDrawnEscort);
            }

            StageSlimeCrateChallengeController existingSlimeCrate =
                stageRoot.GetComponent<StageSlimeCrateChallengeController>();
            if (existingSlimeCrate != null)
            {
                DestroyComponentNow(existingSlimeCrate);
            }

            StageBalloonGalleryController existingBalloonGallery =
                stageRoot.GetComponent<StageBalloonGalleryController>();
            if (existingBalloonGallery != null)
            {
                DestroyComponentNow(existingBalloonGallery);
            }

            StageBalloonCourseController existingBalloonCourse =
                stageRoot.GetComponent<StageBalloonCourseController>();
            if (existingBalloonCourse != null)
            {
                DestroyComponentNow(existingBalloonCourse);
            }

            StageCatEscapeController existingCatEscape =
                stageRoot.GetComponent<StageCatEscapeController>();
            if (existingCatEscape != null)
            {
                DestroyComponentNow(existingCatEscape);
            }

            Stage71PoseRoomsController existingPoseRooms =
                stageRoot.GetComponent<Stage71PoseRoomsController>();
            if (existingPoseRooms != null)
            {
                DestroyComponentNow(existingPoseRooms);
            }

            Stage31UpdraftRelayController existingStage31Relay =
                stageRoot.GetComponent<Stage31UpdraftRelayController>();
            if (existingStage31Relay != null)
            {
                DestroyComponentNow(existingStage31Relay);
            }
        }

        private void ConfigureStageGimmicks(StageData data)
        {
            if (stageRoot == null) return;
            ClearStageGimmicks();
            stageRoot.gameObject.AddComponent<StageGimmickSyncManager>();
            stageRoot.gameObject.AddComponent<StageGimmickLinkController>();
            if (data != null && data.id == "1-2")
            {
                stageRoot.gameObject.AddComponent<StageBalloonGalleryController>();
            }
            if (data != null && data.id == "3-2")
            {
                stageRoot.gameObject.AddComponent<StageBalloonCourseController>();
            }
            if (data != null && data.id == "3-1")
            {
                stageRoot.gameObject.AddComponent<Stage31UpdraftRelayController>();
            }
            if (data != null && data.id == "4-1")
            {
                stageRoot.gameObject.AddComponent<Stage41CoopRunController>();
            }
            if (data != null && data.id == "2-3")
            {
                stageRoot.gameObject.AddComponent<StageCatEscapeController>();
            }
            if (data != null && data.id == "5-2")
            {
                stageRoot.gameObject.AddComponent<StageSlimeCrateChallengeController>();
            }
            if (data != null && data.id == "10-2")
            {
                StageEscortController escort = stageRoot.gameObject.AddComponent<StageEscortController>();
                escort.Configure(data.id);
                foreach (StageBeamEmitter beam in stageRoot.GetComponentsInChildren<StageBeamEmitter>(true))
                    if (beam.TryGetComponent(out StageEditorObject marker))
                        beam.ConfigureSynchronizedPulse(marker.objectId, false);
            }
            if (data != null && data.id == "4-3")
            {
                stageRoot.gameObject.AddComponent<StageBossBattleController>();
            }
            if (data != null && data.id == "6-1")
            {
                stageRoot.gameObject.AddComponent<StageAquariumSealController>();
            }
            if (data != null && data.id == "7-2")
            {
                stageRoot.gameObject.AddComponent<Stage71PoseRoomsController>();
            }
            if (data != null && data.id == "7-1")
            {
                stageRoot.gameObject.AddComponent<StageGrainCarryController>();
            }
            if (data != null && data.id == "7-3")
            {
                foreach (StageBeamEmitter beam in stageRoot.GetComponentsInChildren<StageBeamEmitter>(true))
                    if (beam.TryGetComponent(out StageEditorObject marker))
                        beam.ConfigureSynchronizedPulse(marker.objectId);
            }
            if (data != null && data.id == "8-3")
            {
                stageRoot.gameObject.AddComponent<StageTiltBoardController>();
            }
            if (data != null && data.id == "13-2")
            {
                StageTowerDefenseController towerDefense = stageRoot.gameObject.AddComponent<StageTowerDefenseController>();
                towerDefense.ConfigureHardMode(data.timeLimitSeconds);
            }
            if (data != null && data.id == "9-3")
            {
                StageSlimeMissileSurvivalController slimeMissile = stageRoot.gameObject.AddComponent<StageSlimeMissileSurvivalController>();
                slimeMissile.Configure(data.timeLimitSeconds);
            }
            if (data != null && data.id == "9-2")
            {
                stageRoot.gameObject.AddComponent<StageCoinDescentController>();
            }
            if (data != null && data.id == "9-1")
            {
                stageRoot.gameObject.AddComponent<StageGrainRainController>();
            }
            if (data != null && data.id == "10-1")
            {
                StageIceSpeedrunController speedrun = stageRoot.gameObject.AddComponent<StageIceSpeedrunController>();
                speedrun.Configure(data.timeLimitSeconds);
            }
            if (data != null && data.id == "10-3")
            {
                stageRoot.gameObject.AddComponent<StageRicochetChallengeController>();
            }
            if (data != null && data.id == "11-3")
            {
                stageRoot.gameObject.AddComponent<StageMovingGauntletController>();
            }
            if (data != null && data.id == "12-1")
            {
                stageRoot.gameObject.AddComponent<StageValueCoinChallengeController>();
            }
            if (data != null && data.id == "12-2")
            {
                stageRoot.gameObject.AddComponent<StageCoinRushController>();
            }
            if (data != null && data.id == "12-3")
            {
                stageRoot.gameObject.AddComponent<StageMovingCoinChallengeController>();
            }
            if (data != null && data.id == "13-3")
            {
                stageRoot.gameObject.AddComponent<StageRicochetEnemyChallengeController>();
            }
            if (data != null && data.id == "13-1")
            {
                stageRoot.gameObject.AddComponent<StageHumanCircuitController>();
            }
            if (data != null && data.id == "14-2")
            {
                StageIcicleSeesawSurvivalController survival =
                    stageRoot.gameObject.AddComponent<StageIcicleSeesawSurvivalController>();
                survival.Configure(data.timeLimitSeconds);
            }
            if (data != null && data.id == "14-3")
            {
                stageRoot.gameObject.AddComponent<StageUmbrellaRainController>();
            }
            if (data != null && data.id == "14-1")
            {
                stageRoot.gameObject.AddComponent<StageLaserRelayController>();
            }
            if (data != null && data.id == "15-1")
            {
                stageRoot.gameObject.AddComponent<StageFlyingPlatformBossController>();
            }
            if (data != null && data.id == "15-2")
            {
                stageRoot.gameObject.AddComponent<StageSideScrollBossChaseController>();
            }
            if (data != null && data.id == "15-3")
            {
                stageRoot.gameObject.AddComponent<StageCosmicMimicBossController>();
            }
            if (data != null && data.ruleMode == StageRuleMode.Survival)
            {
                if (data.id == "8-3" || data.id == "9-3" || data.id == "13-2" || data.id == "14-2" || data.id == "14-1" || data.id == "15-1" || data.id == "15-2" || data.id == "15-3")
                {
                    // The stage-specific controller owns its timer, elimination and retry flow.
                }
                else if (data.id == "4-3")
                {
                    // StageBossBattleController is the elimination controller
                    // for this stage. Do not build the 11-2 survival arena.
                }
                else if (data.id == "6-2")
                {
                    StageJumpRopeController jumpRope = stageRoot.gameObject.AddComponent<StageJumpRopeController>();
                    jumpRope.Configure(data.timeLimitSeconds);
                }
                else if (data.id == "8-1")
                {
                    StagePillarSurvivalController pillarSurvival =
                        stageRoot.gameObject.AddComponent<StagePillarSurvivalController>();
                    pillarSurvival.Configure(data.timeLimitSeconds);
                }
                else if (data.id == "14-3")
                {
                    // StageUmbrellaRainController owns elimination and retries.
                }
                else
                {
                    StageSurvivalController survival = stageRoot.gameObject.AddComponent<StageSurvivalController>();
                    survival.Configure(data.timeLimitSeconds);
                }
            }
            else if (data != null && data.ruleMode == StageRuleMode.BlockBreaker)
            {
                if (data.id == "8-2")
                {
                    StageRicochetBreakerController ricochet = stageRoot.gameObject.AddComponent<StageRicochetBreakerController>();
                    ricochet.Configure(data.timeLimitSeconds);
                }
                else
                {
                    StageBlockBreakerController blockBreaker = stageRoot.gameObject.AddComponent<StageBlockBreakerController>();
                    blockBreaker.Configure(data.timeLimitSeconds);
                }
            }
        }

        private static void DestroyComponentNow(Component component)
        {
            if (component == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                DestroyImmediate(component);
            }
            else
            {
                DestroyImmediate(component);
            }
        }

        private void EnsureReferences()
        {
            if (stageRoot == null)
            {
                GameObject root = GameObject.Find("RuntimeStageRoot");
                if (root == null)
                {
                    root = new GameObject("RuntimeStageRoot");
                }

                stageRoot = root.transform;
            }

            if (objectFactory == null)
            {
                objectFactory = GetComponent<StageObjectFactory>();
                if (objectFactory == null)
                {
                    objectFactory = gameObject.AddComponent<StageObjectFactory>();
                }
            }
        }

        internal static void PopulateStage92CoinField(List<StageObjectData> objects)
        {
            if (objects == null)
            {
                return;
            }

            bool expandHorizontalLayout = objects.Exists(item => item != null
                && item.objectId == "9-2_boundary"
                && item.size.x < 30f);

            for (int i = objects.Count - 1; i >= 0; i--)
            {
                StageObjectData item = objects[i];
                if (item == null)
                {
                    continue;
                }

                switch (item.objectId)
                {
                    case "9-2_boundary":
                        item.size = new Vector2(38f, 160f);
                        break;
                    case "9-2_start_floor":
                        item.size = new Vector2(37.35f, item.size.y);
                        break;
                    case "9-2_gun_01":
                        item.position = new Vector2(-2.7f, item.position.y);
                        break;
                    case "9-2_gun_02":
                        item.position = new Vector2(2.7f, item.position.y);
                        break;
                    case "9-2_clock_top":
                        item.position = new Vector2(0f, 0.8f);
                        break;
                }

                if (!string.IsNullOrEmpty(item.objectId)
                    && item.objectId.StartsWith("9-2_wall_spikes_", System.StringComparison.Ordinal))
                {
                    item.position = new Vector2(item.objectId.Contains("_l") ? -18.05f : 18.05f, item.position.y);
                }
                else if (!string.IsNullOrEmpty(item.objectId)
                    && item.objectId.StartsWith("9-2_clock_l", System.StringComparison.Ordinal))
                {
                    item.position = new Vector2(0f, item.position.y);
                }
                else if (!string.IsNullOrEmpty(item.objectId)
                    && item.objectId.StartsWith("9-2_clock_r", System.StringComparison.Ordinal))
                {
                    item.position = new Vector2(0f, item.position.y);
                }

                if (expandHorizontalLayout && !string.IsNullOrEmpty(item.objectId))
                {
                    if (item.objectId.StartsWith("9-2_spike_ball_", System.StringComparison.Ordinal)
                        || item.objectId.StartsWith("9-2_enemy_", System.StringComparison.Ordinal))
                    {
                        item.position = new Vector2(item.position.x * 2f, item.position.y);
                    }
                    else if (item.objectId.StartsWith("9-2_moving_spike_", System.StringComparison.Ordinal))
                    {
                        item.actionStrength *= 2f;
                    }
                }

                if (item != null
                    && item.type == StageObjectType.CollectibleCoin
                    && !string.IsNullOrEmpty(item.objectId)
                    && item.objectId.StartsWith("9-2_coin_", System.StringComparison.Ordinal))
                {
                    objects.RemoveAt(i);
                }
            }

            const int coinCount = 1000;
            for (int index = 1; index <= coinCount; index++)
            {
                float x01 = Halton(index, 2);
                float y01 = Halton(index, 3);
                float diameter = 0.68f + (index % 5) * 0.035f;
                objects.Add(new StageObjectData
                {
                    objectId = $"9-2_coin_{index:0000}",
                    type = StageObjectType.CollectibleCoin,
                    position = new Vector2(
                        Mathf.Lerp(-17.2f, 17.2f, x01),
                        Mathf.Lerp(-5f, -155.5f, y01)),
                    size = new Vector2(diameter, diameter),
                    rotation = (index * 37) % 360
                });
            }
        }

        private static float Halton(int index, int numberBase)
        {
            float result = 0f;
            float fraction = 1f / numberBase;
            while (index > 0)
            {
                result += fraction * (index % numberBase);
                index /= numberBase;
                fraction /= numberBase;
            }
            return result;
        }

        private void ClearStageRoot()
        {
            if (stageRoot == null)
            {
                return;
            }

            // Controllers live on the reusable root, not its terrain children.
            // Remove them synchronously so unscaled timers, coroutines and
            // network callbacks cannot survive a return to a menu/editor.
            ClearStageGimmicks();
            // Weapons create these root-level owners lazily while terrain is
            // built. Clear only here, before rebuilding weapons, rather than
            // in ConfigureStageGimmicks after the new guns have been created.
            DestroyComponentNow(stageRoot.GetComponent<StageGunSystem>());
            DestroyComponentNow(stageRoot.GetComponent<StageBazookaSystem>());
            for (int i = stageRoot.childCount - 1; i >= 0; i--)
            {
                GameObject oldStageObject = stageRoot.GetChild(i).gameObject;
                oldStageObject.SetActive(false);
                Destroy(oldStageObject);
            }
        }
    }
}
