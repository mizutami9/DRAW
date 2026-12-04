using UnityEngine;

namespace DrawBody.Prototype
{
    [RequireComponent(typeof(PlayerController2D))]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class PlayerAbilityController : MonoBehaviour
    {
        public enum JumpTier
        {
            Normal,
            Double,
            Triple
        }

        public enum ArmTier
        {
            NormalReach,
            LongReach,
            FastSwing
        }

        public enum TorsoTier
        {
            Normal,
            HeavySwitch,
            Heavy
        }

        public struct AbilityProfile
        {
            public float LegInk;
            public float ArmInk;
            public float WingInk;
            public float CatLegInk;
            public float CatFrontLegInk;
            public float CatBackLegInk;
            public float TurtleInk;
            public float SlimeInk;
            public float TorsoInk;
            public float TotalInk;
            public DrawManager.Species Species;
            public JumpTier Jump;
            public ArmTier Arm;
            public TorsoTier Torso;
        }

        [SerializeField] private PlayerController2D playerController;
        [SerializeField] private Rigidbody2D rb;
        [SerializeField] private float normalMass = 0.05f;
        [SerializeField] private float heavySwitchMass = 0.2f;
        [SerializeField] private float heavyMass = 0.35f;
        [SerializeField] private float inkMassScale = 0.001f;

        public AbilityProfile CurrentProfile { get; private set; }
        internal bool HasCustomAchievementDrawing { get; private set; }
        internal bool AchievementDrawingMirrored { get; private set; }
        internal bool AchievementDrawingHasSingleStroke { get; private set; }

        private void Awake()
        {
            if (playerController == null)
            {
                playerController = GetComponent<PlayerController2D>();
            }

            if (rb == null)
            {
                rb = GetComponent<Rigidbody2D>();
            }

            ApplyProfile(CreateDefaultProfile());
        }

        public AbilityProfile ApplyFromDrawing(DrawManager drawManager)
        {
            AbilityProfile profile = CalculateProfile(drawManager);
            HasCustomAchievementDrawing = drawManager.InspectAchievementDrawing(out bool hasSingleStroke);
            AchievementDrawingMirrored = drawManager.IsCharacterMirrored;
            AchievementDrawingHasSingleStroke = hasSingleStroke;
            ApplyProfile(profile);
            return profile;
        }

#if NICO_DRAW_AI_TEST
        internal void ForceSpeciesForTest(DrawManager.Species species)
        {
            AbilityProfile profile = CurrentProfile;
            profile.Species = species;
            ApplyProfile(profile);
        }
#endif

        public static AbilityProfile CalculateProfile(DrawManager drawManager)
        {
            DrawManager.Species species = drawManager.CurrentSpecies;
            float legInk = GetInkIfActive(drawManager, DrawManager.BodyPart.LeftLeg)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.RightLeg)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.LeftFrontLeg)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.RightFrontLeg)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.LeftBackLeg)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.RightBackLeg);
            float armInk = GetInkIfActive(drawManager, DrawManager.BodyPart.LeftArm)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.RightArm)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.LeftWing)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.RightWing)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.Tail);
            float wingInk = GetInkIfActive(drawManager, DrawManager.BodyPart.LeftWing)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.RightWing);
            float catFrontLegInk = GetInkIfActive(drawManager, DrawManager.BodyPart.LeftFrontLeg)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.RightFrontLeg);
            float catBackLegInk = GetInkIfActive(drawManager, DrawManager.BodyPart.LeftBackLeg)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.RightBackLeg);
            float catLegInk = catFrontLegInk + catBackLegInk;
            float slimeInk = GetInkIfActive(drawManager, DrawManager.BodyPart.SlimeBody);
            float torsoInk = GetInkIfActive(drawManager, DrawManager.BodyPart.Torso)
                + GetInkIfActive(drawManager, DrawManager.BodyPart.SlimeBody);
            float totalInk = CalculateTotalInk(drawManager);

            return new AbilityProfile
            {
                Species = species,
                LegInk = legInk,
                ArmInk = armInk,
                WingInk = wingInk,
                CatLegInk = catLegInk,
                CatFrontLegInk = catFrontLegInk,
                CatBackLegInk = catBackLegInk,
                TurtleInk = species == DrawManager.Species.Turtle ? totalInk : 0f,
                SlimeInk = slimeInk,
                TorsoInk = torsoInk,
                TotalInk = totalInk,
                Jump = legInk >= 160f ? JumpTier.Triple : legInk >= 100f ? JumpTier.Double : JumpTier.Normal,
                Arm = armInk >= 80f ? ArmTier.FastSwing : armInk >= 50f ? ArmTier.LongReach : ArmTier.NormalReach,
                Torso = torsoInk >= 80f ? TorsoTier.Heavy : torsoInk >= 50f ? TorsoTier.HeavySwitch : TorsoTier.Normal
            };
        }

        private static float GetInkIfActive(DrawManager drawManager, DrawManager.BodyPart part)
        {
            return drawManager.IsPartActive(part) ? drawManager.GetInk(part) : 0f;
        }

        private static float CalculateTotalInk(DrawManager drawManager)
        {
            float total = 0f;
            foreach (DrawManager.BodyPart part in System.Enum.GetValues(typeof(DrawManager.BodyPart)))
            {
                if (drawManager.IsPartActive(part))
                {
                    total += drawManager.GetInk(part);
                }
            }

            return total;
        }

        public static string GetProfileSummary(AbilityProfile profile)
        {
            switch (profile.Species)
            {
                case DrawManager.Species.Cat:
                    return LocalizationManager.Format(
                        "ability_cat_status",
                        profile.CatBackLegInk,
                        PlayerController2D.CalculateCatMoveSpeedMultiplier(profile.CatBackLegInk),
                        profile.CatFrontLegInk,
                        PlayerController2D.CalculateCatScratchRangeMultiplier(profile.CatFrontLegInk));
                case DrawManager.Species.Bird:
                    return LocalizationManager.Format(
                        "ability_bird_status",
                        profile.WingInk,
                        PlayerController2D.CalculateBirdGlideFallSpeed(profile.WingInk));
                case DrawManager.Species.Turtle:
                    return LocalizationManager.T("ability_turtle_status");
                case DrawManager.Species.Slime:
                    return LocalizationManager.Format(
                        "ability_slime_status",
                        profile.SlimeInk,
                        PlayerController2D.CalculateSlimeSpikeLength(profile.SlimeInk));
                default:
                    return LocalizationManager.Format(
                        "ability_human_status_combined",
                        profile.ArmInk,
                        ArmSwingController.CalculateArmStrengthMultiplier(profile.ArmInk),
                        profile.LegInk,
                        CalculateHumanJumpMultiplier(profile.LegInk));
            }
        }

        private void ApplyProfile(AbilityProfile profile)
        {
            CurrentProfile = profile;
            playerController.SetJumpMultiplier(profile.Species == DrawManager.Species.Human
                ? CalculateHumanJumpMultiplier(profile.LegInk)
                : 1f);
            playerController.ApplySpeciesMovement(
                profile.Species,
                profile.WingInk,
                profile.CatBackLegInk,
                profile.TurtleInk,
                profile.SlimeInk);

            if (rb != null)
            {
                rb.mass = Mathf.Max(GetMass(profile.Torso), Mathf.Max(normalMass, profile.TotalInk * inkMassScale));
            }
        }

        private AbilityProfile CreateDefaultProfile()
        {
            return new AbilityProfile
            {
                TotalInk = normalMass / Mathf.Max(inkMassScale, 0.001f),
                Jump = JumpTier.Normal,
                Arm = ArmTier.NormalReach,
                Torso = TorsoTier.Normal
            };
        }

        private static float GetJumpMultiplier(JumpTier tier)
        {
            switch (tier)
            {
                case JumpTier.Double:
                    return 1.5f;
                case JumpTier.Triple:
                    return 2f;
                default:
                    return 1f;
            }
        }

        public static float CalculateHumanJumpMultiplier(float legInk)
        {
            float ratio = Mathf.Clamp01(Mathf.Max(0f, legInk) / 160f);
            // The human should feel capable with the stock drawing while long
            // legs still provide a visible, bounded upgrade.  The requested
            // range is 1.5x at minimum and 1.2 times the former 1.5x cap.
            return Mathf.Lerp(1.5f, 1.8f, ratio * ratio);
        }

        private float GetMass(TorsoTier tier)
        {
            switch (tier)
            {
                case TorsoTier.HeavySwitch:
                    return heavySwitchMass;
                case TorsoTier.Heavy:
                    return heavyMass;
                default:
                    return normalMass;
            }
        }

        private static string GetJumpLabel(JumpTier tier)
        {
            switch (tier)
            {
                case JumpTier.Double:
                    return LocalizationManager.T("jump_double");
                case JumpTier.Triple:
                    return LocalizationManager.T("jump_triple");
                default:
                    return LocalizationManager.T("jump_normal");
            }
        }

        private static string GetArmLabel(ArmTier tier)
        {
            switch (tier)
            {
                case ArmTier.LongReach:
                    return LocalizationManager.T("arm_long");
                case ArmTier.FastSwing:
                    return LocalizationManager.T("arm_fast");
                default:
                    return LocalizationManager.T("arm_normal");
            }
        }

        private static string GetTorsoLabel(TorsoTier tier)
        {
            switch (tier)
            {
                case TorsoTier.HeavySwitch:
                    return LocalizationManager.T("torso_switch");
                case TorsoTier.Heavy:
                    return LocalizationManager.T("torso_heavy");
                default:
                    return LocalizationManager.T("torso_normal");
            }
        }
    }
}
