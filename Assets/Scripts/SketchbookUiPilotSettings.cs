using UnityEngine;

namespace DrawBody.Prototype
{
    [CreateAssetMenu(menuName="NICO DRAW/UI sketchbook pilot")]
    public sealed class SketchbookUiPilotSettings : ScriptableObject
    {
        public bool stageSelect = true;
        public bool characterDrawing = true;
        public bool otherScreens = true;
        public bool enableInPlayerBuilds;
    }
}
