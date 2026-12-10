using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // Explicit release scope. Later worlds and the title retain their own appearance.
    public static class StageArtRollout
    {
        private static readonly Dictionary<string,TitleCrayonSurfaceProfile> profiles=new Dictionary<string,TitleCrayonSurfaceProfile>();
        private static readonly Dictionary<int,Stage11ArtDirector> directors=new Dictionary<int,Stage11ArtDirector>();
        public static void Register(Transform root,Stage11ArtDirector director){directors[root.GetInstanceID()]=director;}
        public static void NotifyLooseTerrain(Transform root)
        {if(root!=null && directors.TryGetValue(root.GetInstanceID(),out var director) && director!=null)director.QueueTerrainRefresh();}
        public static void Unregister(Transform root,Stage11ArtDirector director)
        {if(root!=null && directors.TryGetValue(root.GetInstanceID(),out var current) && current==director)directors.Remove(root.GetInstanceID());}
        public static void NotifyCreated(Transform root,StageObjectData data,GameObject created)
        {
            if(root==null || !directors.TryGetValue(root.GetInstanceID(),out var director) || director==null)return;
            var type=data.type;
            if(type==StageObjectType.Platform || type==StageObjectType.Wall || type==StageObjectType.Ceiling || type==StageObjectType.StageBoundary)director.QueueTerrainRefresh();
            if(type==StageObjectType.WoodBox || type==StageObjectType.JumpPad || type==StageObjectType.Spring || !string.IsNullOrEmpty(data.linkTargetId))
                director.TrackVisualObject(created.GetComponent<StageEditorObject>());
        }
        public static bool Includes(string stageId)
        {
            if(string.IsNullOrEmpty(stageId))return false;
            int split=stageId.IndexOf('-');
            return split>0 && split==stageId.Length-2 && int.TryParse(stageId.Substring(0,split),out int world)
                && world>=1 && world<=15 && stageId[split+1]>='1' && stageId[split+1]<='3';
        }
        public static string Theme(string stageId)
        {
            if(StageObjectFactory.IsCaveStageId(stageId))return "Cave";
            if(StageObjectFactory.IsUnderwaterStageId(stageId))return "Underwater";
            if(StageObjectFactory.IsNightCityStageId(stageId))return "NightCity";
            if(StageObjectFactory.IsFactoryStageId(stageId))return "Factory";
            if(StageObjectFactory.IsSpaceStageId(stageId))return "Space";
            if(StageObjectFactory.IsSnowfieldStageId(stageId))return "Snowfield";
            if(StageObjectFactory.IsAmusementParkStageId(stageId))return "AmusementPark";
            if(StageObjectFactory.IsCompetitionArenaStageId(stageId))return "CompetitionArena";
            return "Meadow";
        }
        public static TitleCrayonSurfaceProfile Profile(string stageId)
        {
            string theme=Theme(stageId);
            if(!profiles.TryGetValue(theme,out var profile) || profile==null)
            {
                profile=Resources.Load<TitleCrayonSurfaceProfile>(theme=="Meadow"?"UI/TitleRenewal/Stage11MeadowA":"UI/StageArt/"+theme);
                profiles[theme]=profile;
            }
            return profile;
        }
        public static bool MatchesProfile(string stageId,TitleCrayonSurfaceProfile profile)
        {return profile==Profile(stageId) || Theme(stageId)=="Underwater" && profile==Resources.Load<TitleCrayonSurfaceProfile>("UI/StageArt/UnderwaterSand")
            || stageId=="10-1" && profile==Resources.Load<TitleCrayonSurfaceProfile>("UI/StageArt/Ice")
            || stageId=="11-3" && profile==Resources.Load<TitleCrayonSurfaceProfile>("UI/StageArt/MovingPlatform");}
        public static void ApplyTerrain(string stageId,StageObjectData data,GameObject created)
        {
            if(!Includes(stageId) || data==null || created==null)return;
            if(data.type==StageObjectType.StageBoundary)
            {TitleCrayonSurface.AttachFrame(created,Profile(stageId));return;}
            bool ice=stageId=="10-1" && (data.type==StageObjectType.IceFloor || data.type==StageObjectType.SlipperySlope);
            bool moving=stageId=="11-3" && data.type==StageObjectType.MovingPlatform;
            if(!ice && !moving && data.type!=StageObjectType.Platform && data.type!=StageObjectType.Wall && data.type!=StageObjectType.Ceiling && data.type!=StageObjectType.FallingFloor)return;
            if(data.pathPoints!=null && data.pathPoints.Length>0)return;
            var appearance=ice?Resources.Load<TitleCrayonSurfaceProfile>("UI/StageArt/Ice"):moving?Resources.Load<TitleCrayonSurfaceProfile>("UI/StageArt/MovingPlatform"):Profile(stageId);
            TitleCrayonSurface.AttachRectangularTerrain(created,appearance);
        }
        public static void ApplyProceduralTerrain(string stageId,Transform root)
        {
            if(!Includes(stageId) || root==null)return;
            foreach(var box in root.GetComponentsInChildren<BoxCollider2D>(true))
            {
                if(box.isTrigger || box.GetComponentInParent<StageEditorObject>()!=null || box.GetComponentInParent<Rigidbody2D>()!=null
                    || box.GetComponent<StageSideBossFloor>()!=null || box.GetComponentInParent<TitleCrayonSurface>()!=null)continue;
                string name=box.name;
                if(name.Contains("Scratch") || name.Contains("Gate") || name.Contains("Door") || name.Contains("Breakable") || name.Contains("Trap"))continue;
                bool plain=box.CompareTag("Ground") || box.gameObject.layer==6 && (name.Contains("Floor") || name.Contains("Ceiling") || name.Contains("Wall"));
                if(plain)TitleCrayonSurface.AttachColliderTerrain(box,Profile(stageId));
            }
        }
        public static Bounds ArtBounds(Transform root)
        {
            bool found=false;Bounds bounds=new Bounds(Vector3.zero,new Vector3(32,18,0));
            foreach(var box in root.GetComponentsInChildren<BoxCollider2D>())
            {
                if(box.isTrigger || box.gameObject.layer!=6)continue;
                if(!found){bounds=box.bounds;found=true;}else bounds.Encapsulate(box.bounds);
            }
            if(!found)foreach(var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if(renderer.GetComponentInParent<Stage11ArtDirector>()!=null || renderer.bounds.size.sqrMagnitude<=0)continue;
                if(!found){bounds=renderer.bounds;found=true;}else bounds.Encapsulate(renderer.bounds);
            }
            return bounds;
        }
    }
}
