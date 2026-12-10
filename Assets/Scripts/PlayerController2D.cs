using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(Collider2D))]
    public sealed class PlayerController2D : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float moveSpeed = 7f;
        [SerializeField] private float acceleration = 70f;
        [SerializeField] private float deceleration = 90f;
        [SerializeField] private float jumpVelocity = 13f;
        [SerializeField] private float coyoteTime = 0.1f;
        [SerializeField] private float jumpBufferTime = 0.1f;
        private const float LargestWingGlideFallSpeed = -0.3f;
        private const float SmallestWingGlideFallSpeed = -3f;
        private const float FullGlideWingInk = 700f;
        private const float FullSpeedCatLegInk = 240f;
        public const float MaximumSlimeAbilityInk = 700f;
        private const float FallbackGameplayGravityScale = 3.3f;
        private const int WallJumpTrajectoryDashCount = 14;
        private const float WallJumpTrajectoryDuration = 0.95f;
        [SerializeField] private float slimeWallJumpHorizontalSpeed = 22f;
        [SerializeField] private float slimeWallJumpVerticalSpeed = 14.5f;
        [SerializeField] private float slimeWallJumpControlLockDuration = 0.26f;
        [SerializeField] private float slimeWallJumpMomentumDuration = 0.9f;
        [SerializeField] private float slimeWallJumpAirDrag = 1.5f;

        [Header("Ground Check")]
        [SerializeField] private Transform groundCheck;
        [SerializeField] private Vector2 groundCheckSize = new Vector2(1.2f, 0.18f);
        [SerializeField] private LayerMask groundLayer;
        [SerializeField] private float groundProbePadding = 0.08f;
        [SerializeField] private float slopeProbeDistance = 0.55f;
        [SerializeField] private float slopeAssistMaxAngle = 50f;

        private Rigidbody2D rb;
        private RigidbodyType2D gameplayBodyType;
        private float gameplayGravityScale;
        internal float NormalGameplayGravityScale => gameplayGravityScale > 0f
            ? gameplayGravityScale : FallbackGameplayGravityScale;
        private bool gameplayFreezeRotation;
        private BodyBuilder bodyBuilder;
        private PlayerAbilityController abilityController;
        private StageManager stageManager;
        private float horizontalInput;
        private float lastGroundedAt = -100f;
        private float lastJumpPressedAt = -100f;
        private bool controlsEnabled = true;
        private float jumpMultiplier = 1f;
        private float stageAirJumpStrength = -1f;
        private float moveSpeedMultiplier = 1f;
        private float temporarySpeedMultiplier = 1f;
        private float temporarySpeedRemaining;
        private float EffectiveMoveSpeedMultiplier => moveSpeedMultiplier * temporarySpeedMultiplier;
        private float jumpVelocityMultiplier = 1f;
        private bool canGlide;
        private float currentGlideFallSpeed;
        private float currentSlimeWallSlideSpeed;
        private bool canWallStick;
        private DrawManager.Species currentSpecies = DrawManager.Species.Human;
        private bool wasGliding;
        private AudioSource birdGlideAudioSource;
        private bool wasWallSticking;
        private bool isTouchingSlimeWall;
        private float nextFootstepTime;
        private bool slimMode;
        private int lastWallSide;
        private float wallJumpControlLockUntil = -100f;
        private float wallJumpMomentumUntil = -100f;
        private float wallJumpLockedVelocityX;
        private int wallJumpSourceSide;
        private int facingDirection = 1;
        private bool turtleShelled;
        private bool turtleTurnHeld;
        private Vector2 groundNormal = Vector2.up;
        private bool groundedOnIce;
        private bool groundedOnRaceIce;
        private Vector2 supportVelocity;
        private Rigidbody2D supportBody;
        private DirectionalMovingPlatform shelledTurtleSupport;
        private StageMovingGauntletPlatform gauntletGroundSupport;
        private float supportNormalScore;
        private float supportSampleFixedTime = -100f;
        private float jumpProtectionStartedAt = -100f;
        private float jumpProtectionUntil = -100f;
        private float protectedJumpVelocity;
        private readonly RaycastHit2D[] groundRayResults = new RaycastHit2D[24];
        private readonly List<ContactPoint2D> bodyContacts = new List<ContactPoint2D>(32);
        private readonly List<Collider2D> wallOverlapResults = new List<Collider2D>(16);
        private ContactFilter2D groundContactFilter;
        private ContactFilter2D wallContactFilter;
        private Collider2D[] bodyColliderCache;
        private LineRenderer[] wallJumpTrajectoryLines;
        private Material wallJumpTrajectoryMaterial;
        private bool scriptedInputEnabled;
        private float scriptedHorizontalInput;
        private bool scriptedJumpHeld;
        private bool scriptedJumpPressed;
        private bool friendCarried;
        private bool humanCarryStruggling;
        private float weaponRecoilMomentumUntil = -100f;
        private float dynamiteMomentumUntil = -100f;
        private float environmentalWindUntil = -100f;
        private Vector2 environmentalWindVelocity;
        private bool remoteActionStateEnabled;
        private bool remoteGrounded;
        private bool remoteWallSticking;
        private bool remoteGliding;
        private bool remoteActionSequencesInitialized;
        private int lastRemoteJumpSequence;
        private int lastRemoteLandingSequence;
        private int jumpEventSequence;
        private int landingEventSequence;
        private bool lastLandingWasHard;
        private float remoteRespawnGraceUntil;
        private LocalPlayerInputBinding inputBinding;
        private float movementDiagnosticStartedAt = -1f;
        private Vector2 movementDiagnosticStartPosition;
        private float nextMovementDiagnosticLogAt;
        private bool movementInputLogged;

        public bool IsGrounded { get; private set; }
        public bool ControlsEnabled => controlsEnabled && !StageDrawOverlay.BlocksMovement(this);
        public bool IsFriendCarried => friendCarried;
        public bool IsHumanCarryStruggling => humanCarryStruggling;
        public int FacingDirection => facingDirection;
        public bool IsInvulnerable => currentSpecies == DrawManager.Species.Turtle && turtleShelled
            || Time.unscaledTime < remoteRespawnGraceUntil;
        public bool IsTurtleShelled => currentSpecies == DrawManager.Species.Turtle && turtleShelled;
        public bool IsWallSticking => wasWallSticking;
        public bool IsGliding => wasGliding;
        public bool IsAnimationGrounded => remoteActionStateEnabled ? remoteGrounded : IsGrounded;
        public int JumpEventSequence => jumpEventSequence;
        public int LandingEventSequence => landingEventSequence;
        // Presentation reads the existing replicated sequence; no additional packets.
        public int VisualLandingEventSequence => remoteActionStateEnabled ? lastRemoteLandingSequence : landingEventSequence;
        public bool LastLandingWasHard => lastLandingWasHard;
        public float TemporarySpeedBoostMultiplier => temporarySpeedMultiplier;
        public float TemporarySpeedBoostRemaining => temporarySpeedRemaining;
        public DrawManager.Species CurrentSpecies => currentSpecies;
        public bool HasWeaponRecoilMomentum => Time.fixedTime < weaponRecoilMomentumUntil;
        public LocalPlayerInputBinding InputBinding => inputBinding != null
            ? inputBinding
            : inputBinding = GetComponent<LocalPlayerInputBinding>();

        public float ReadLocalMoveX()
        {
            LocalPlayerInputBinding binding = InputBinding;
            if (binding == null) return Input.GetAxisRaw("Horizontal");
            return binding.ReadMoveX();
        }

        public bool ReadLocalJumpPressed()
        {
            LocalPlayerInputBinding binding = InputBinding;
            bool keyboard = binding == null || binding.UsesLegacyKeyboardMouse;
            bool legacyInputManager = binding == null;
            return binding != null && binding.JumpPressed()
                || keyboard && (Input.GetKeyDown(KeyCode.W)
                    || Input.GetKeyDown(KeyCode.UpArrow)
                    || currentSpecies != DrawManager.Species.Turtle
                    && (Input.GetKeyDown(KeyCode.Space)
                        || legacyInputManager && Input.GetButtonDown("Jump")));
        }

        public bool ReadLocalJumpHeld()
        {
            LocalPlayerInputBinding binding = InputBinding;
            bool keyboard = binding == null || binding.UsesLegacyKeyboardMouse;
            bool legacyInputManager = binding == null;
            return binding != null && binding.JumpHeld()
                || keyboard && (Input.GetKey(KeyCode.Space)
                    || legacyInputManager && Input.GetButton("Jump"));
        }

        public bool ReadLocalAbilityPressed()
        {
            LocalPlayerInputBinding binding = InputBinding;
            return binding != null && binding.AbilityPressed()
                || (binding == null || binding.UsesLegacyKeyboardMouse) && Input.GetKeyDown(KeyCode.F);
        }

        public bool ReadLocalAbilityHeld()
        {
            LocalPlayerInputBinding binding = InputBinding;
            return binding != null && binding.AbilityHeld()
                || (binding == null || binding.UsesLegacyKeyboardMouse) && Input.GetKey(KeyCode.F);
        }

        public bool ReadLocalPrimaryPressed()
        {
            LocalPlayerInputBinding binding = InputBinding;
            return binding != null && binding.PrimaryPressed()
                || (binding == null || binding.UsesLegacyKeyboardMouse) && Input.GetMouseButtonDown(0);
        }

        public Vector2 ReadLocalAimDirection() => InputBinding != null
            ? InputBinding.ReadAim()
            : Vector2.zero;

        public void ApplySpeedBoost(float multiplier, float duration)
        {
            float clampedMultiplier = Mathf.Clamp(multiplier, 1f, 3f);
            float clampedDuration = Mathf.Clamp(duration, 0.1f, 10f);
            if (clampedMultiplier >= temporarySpeedMultiplier)
            {
                temporarySpeedMultiplier = clampedMultiplier;
            }
            temporarySpeedRemaining = Mathf.Max(temporarySpeedRemaining, clampedDuration);
            PlayerSpeedBoostEffect effect = GetComponent<PlayerSpeedBoostEffect>();
            if (effect == null) effect = gameObject.AddComponent<PlayerSpeedBoostEffect>();
            effect.Activate(clampedMultiplier, clampedDuration);
        }

        public void ApplyWeaponRecoil(Vector2 velocityChange)
        {
            if (rb == null || rb.bodyType != RigidbodyType2D.Dynamic
                || velocityChange.sqrMagnitude < 0.01f) return;
            float speedLimit = Mathf.Max(28f, velocityChange.magnitude);
            rb.linearVelocity = Vector2.ClampMagnitude(
                rb.linearVelocity + velocityChange, speedLimit);
            // Normal movement acceleration is intentionally strong. Without a
            // brief momentum window it cancels bazooka recoil in a few physics
            // frames and the carried pair appears not to move at all.
            weaponRecoilMomentumUntil = Mathf.Max(
                weaponRecoilMomentumUntil,
                Time.fixedTime + (velocityChange.magnitude > 28f ? 0.72f : 0.48f));
            IsGrounded = false;
        }

        public void RollbackWeaponRecoil(Vector2 appliedVelocityChange)
        {
            if (rb == null || rb.bodyType != RigidbodyType2D.Dynamic
                || appliedVelocityChange.sqrMagnitude < 0.01f) return;
            rb.linearVelocity -= appliedVelocityChange;
        }

        internal void LaunchFromDynamite(Vector2 velocity)
        {
            if (rb == null || !rb.simulated || rb.bodyType != RigidbodyType2D.Dynamic) return;
            rb.linearVelocity = velocity;
            IsGrounded = false;
            dynamiteMomentumUntil = Time.fixedTime + 0.4f;
        }

        public void SetEnvironmentalWind(Vector2 driftVelocity, float duration = 0.12f)
        {
            if (rb == null || rb.bodyType != RigidbodyType2D.Dynamic) return;
            // Sustained wind is a signed drift, not a window of weakened braking.
            // Retaining the old movement direction made a leftward blizzard feel
            // like a rightward push after running to the right.
            environmentalWindVelocity = driftVelocity;
            environmentalWindUntil = Time.fixedTime + Mathf.Clamp(duration, 0.04f, 0.3f);
            rb.linearVelocity += Vector2.up * (driftVelocity.y * Time.fixedDeltaTime);
        }

        private bool scriptedTurtleTurnHeld;

        public void SetScriptedInput(float horizontal, bool jumpHeld, bool jumpPressed = false, bool turtleTurnHeld = false)
        {
            scriptedInputEnabled = true;
            scriptedHorizontalInput = Mathf.Clamp(horizontal, -1f, 1f);
            horizontalInput = scriptedHorizontalInput;
            scriptedJumpHeld = jumpHeld;
            scriptedTurtleTurnHeld = turtleTurnHeld;
            if (jumpPressed)
            {
                lastJumpPressedAt = Time.time;
            }
        }

        public void ClearScriptedInput()
        {
            scriptedInputEnabled = false;
            scriptedHorizontalInput = 0f;
            scriptedJumpHeld = false;
            scriptedJumpPressed = false;
            scriptedTurtleTurnHeld = false;
        }

        public void ApplyRemoteTurtleShellState(bool active)
        {
            SetTurtleShellState(active && currentSpecies == DrawManager.Species.Turtle);
        }

        public void ApplyRemoteFacingDirection(int direction)
        {
            // Older peers do not send this field and deserialize it as zero.
            if (direction == 0)
            {
                return;
            }

            int nextDirection = direction < 0 ? -1 : 1;
            if (nextDirection == facingDirection)
            {
                return;
            }

            facingDirection = nextDirection;
            bodyBuilder?.SetFacingDirection(facingDirection);
        }

        public void ApplyRemoteActionState(
            bool grounded,
            bool wallSticking,
            bool gliding,
            int jumpSequence,
            int landingSequence,
            bool hardLanding,
            float speedBoostMultiplier,
            float speedBoostRemaining,
            float respawnGraceRemaining)
        {
            remoteActionStateEnabled = true;
            remoteGrounded = grounded;
            remoteWallSticking = wallSticking;
            remoteGliding = gliding;
            if (respawnGraceRemaining > 0f)
            {
                remoteRespawnGraceUntil = Mathf.Max(
                    remoteRespawnGraceUntil,
                    Time.unscaledTime + respawnGraceRemaining);
            }

            if (!remoteActionSequencesInitialized)
            {
                remoteActionSequencesInitialized = true;
                lastRemoteJumpSequence = jumpSequence;
                lastRemoteLandingSequence = landingSequence;
            }
            else
            {
                if (jumpSequence > lastRemoteJumpSequence)
                {
                    PlayJumpSound(false);
                }
                if (landingSequence > lastRemoteLandingSequence)
                {
                    PlayLandingSound(hardLanding, false);
                }
                lastRemoteJumpSequence = Mathf.Max(lastRemoteJumpSequence, jumpSequence);
                lastRemoteLandingSequence = Mathf.Max(lastRemoteLandingSequence, landingSequence);
            }

            if (speedBoostRemaining > 0.03f && speedBoostMultiplier > 1.01f)
            {
                PlayerSpeedBoostEffect effect = GetComponent<PlayerSpeedBoostEffect>();
                if (effect == null) effect = gameObject.AddComponent<PlayerSpeedBoostEffect>();
                effect.Activate(speedBoostMultiplier, speedBoostRemaining);
            }
        }

        public void InvalidateBodyColliderCache()
        {
            bodyColliderCache = null;
            if (stageManager != null && stageManager.GetComponent<RespawnCollisionProtection>() != null)
                RespawnCollisionProtection.RefreshBody(stageManager, this);
        }

        public void SetJumpMultiplier(float multiplier)
        {
            jumpMultiplier = Mathf.Max(0.1f, multiplier);
        }

        public void SetStageAirJumpStrength(float strength)
        {
            stageAirJumpStrength = strength > 0f ? strength : -1f;
        }

        public static float CalculateBirdGlideFallSpeed(float wingInk)
        {
            float wingSize = Mathf.Clamp01(Mathf.Max(0f, wingInk) / FullGlideWingInk);
            return Mathf.Lerp(SmallestWingGlideFallSpeed, LargestWingGlideFallSpeed, wingSize);
        }

        public static float CalculateCatMoveSpeedMultiplier(float legInk)
        {
            float ratio = Mathf.Clamp01(Mathf.Max(0f, legInk) / FullSpeedCatLegInk);
            return Mathf.Lerp(1f, 6f, ratio * ratio);
        }

        public static float CalculateCatScratchRangeMultiplier(float frontLegInk)
        {
            return Mathf.Lerp(1f, 3f, Mathf.Clamp01(Mathf.Max(0f, frontLegInk) / FullSpeedCatLegInk));
        }

        public static float CalculateSlimeStickStrength(float slimeInk)
        {
            float inkRatio = Mathf.Clamp01(Mathf.Max(0f, slimeInk) / MaximumSlimeAbilityInk);
            return Mathf.Lerp(1f, 0.15f, inkRatio);
        }

        public static float CalculateSlimeSpikeLength(float slimeInk)
        {
            float lowInkRatio = 1f - Mathf.Clamp01(Mathf.Max(0f, slimeInk) / MaximumSlimeAbilityInk);
            return Mathf.Lerp(1.8f, 7f, lowInkRatio * lowInkRatio);
        }

        public static float CalculateSlimeMoveSpeedMultiplier(float slimeInk)
        {
            float inkRatio = Mathf.Clamp01(Mathf.Max(0f, slimeInk) / MaximumSlimeAbilityInk);
            return Mathf.Lerp(0.55f, 1.75f, inkRatio);
        }

        public static float CalculateSlimeJumpMultiplier(float slimeInk)
        {
            float inkRatio = Mathf.Clamp01(Mathf.Max(0f, slimeInk) / MaximumSlimeAbilityInk);
            return Mathf.Lerp(0.6f, 1.55f, inkRatio);
        }

        public void ApplySpeciesMovement(
            DrawManager.Species species,
            float wingInk = 0f,
            float catLegInk = 0f,
            float turtleInk = 0f,
            float slimeInk = 0f)
        {
            bool preserveTurtleShell = species == DrawManager.Species.Turtle
                && currentSpecies == DrawManager.Species.Turtle
                && turtleShelled;
            if (!preserveTurtleShell)
            {
                SetTurtleShellState(false);
            }
            SetTurtleRotation(false, true);
            currentSpecies = species;
            if (species != DrawManager.Species.Bird)
            {
                StopBirdGlideAudio();
            }
            moveSpeedMultiplier = 1f;
            jumpVelocityMultiplier = 1f;
            canGlide = false;
            canWallStick = false;
            slimMode = false;
            currentGlideFallSpeed = CalculateBirdGlideFallSpeed(wingInk);
            currentSlimeWallSlideSpeed = -0.35f;

            switch (species)
            {
                case DrawManager.Species.Cat:
                    moveSpeedMultiplier = CalculateCatMoveSpeedMultiplier(catLegInk);
                    jumpVelocityMultiplier = 1.8f;
                    break;
                case DrawManager.Species.Bird:
                    canGlide = true;
                    jumpVelocityMultiplier = 0.85f;
                    break;
                case DrawManager.Species.Turtle:
                    moveSpeedMultiplier = 0.78f;
                    jumpVelocityMultiplier = 0.82f;
                    break;
                case DrawManager.Species.Slime:
                    canWallStick = true;
                    moveSpeedMultiplier = 1f;
                    jumpVelocityMultiplier = 1f;
                    break;
            }
        }

        private void Awake()
        {
            if (Application.isPlaying && GetComponent<CharacterJuice>() == null) gameObject.AddComponent<CharacterJuice>();
            rb = GetComponent<Rigidbody2D>();
            inputBinding = GetComponent<LocalPlayerInputBinding>();
            if (inputBinding == null)
            {
                inputBinding = gameObject.AddComponent<LocalPlayerInputBinding>();
                inputBinding.BindAutoPrimary();
            }
            // The same player object is reused when changing stages. Some
            // mechanics temporarily suspend it, so retain the authored gameplay
            // state instead of relying on the current (possibly suspended) state
            // when a later stage starts.
            // Local/remote extra players are cloned from the live player object.
            // If that source happens to be suspended at the instant of cloning,
            // do not adopt Kinematic/gravity-zero as the clone's normal state.
            gameplayBodyType = RigidbodyType2D.Dynamic;
            gameplayGravityScale = rb.gravityScale > 0f
                ? rb.gravityScale
                : FallbackGameplayGravityScale;
            gameplayFreezeRotation = true;
            // Players can be launched at high speed by another Human. Discrete
            // collision detection can step completely through thin platforms,
            // especially with high-ink arms, so player bodies always use CCD.
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            bodyBuilder = GetComponent<BodyBuilder>();
            abilityController = GetComponent<PlayerAbilityController>();
            stageManager = Object.FindFirstObjectByType<StageManager>();
            groundContactFilter = new ContactFilter2D();
            groundContactFilter.SetLayerMask(groundLayer);
            groundContactFilter.useTriggers = false;
            wallContactFilter = new ContactFilter2D();
            wallContactFilter.useTriggers = false;
            wallContactFilter.useLayerMask = false;
            wallContactFilter.useDepth = false;
            wallContactFilter.useNormalAngle = false;

            if (groundCheck == null)
            {
                GameObject check = new GameObject("GroundCheck");
                check.transform.SetParent(transform);
                check.transform.localPosition = new Vector3(0f, -1.25f, 0f);
                groundCheck = check.transform;
            }

            CreateWallJumpTrajectoryPreview();
        }

        private void OnDestroy()
        {
            StopBirdGlideAudio();
            if (wallJumpTrajectoryMaterial != null)
            {
                Destroy(wallJumpTrajectoryMaterial);
            }
        }

        private void Update()
        {
            if (temporarySpeedRemaining > 0f)
            {
                temporarySpeedRemaining = Mathf.Max(0f, temporarySpeedRemaining - Time.deltaTime);
                if (temporarySpeedRemaining <= 0f)
                {
                    temporarySpeedMultiplier = 1f;
                }
            }

            if (!ControlsEnabled)
            {
                horizontalInput = 0f;
                return;
            }

            if (IsInactiveSharedLocalPlayer())
            {
                horizontalInput = 0f;
                scriptedJumpPressed = false;
                lastJumpPressedAt = -100f;
                return;
            }

            horizontalInput = scriptedInputEnabled
                ? scriptedHorizontalInput
                : ReadLocalMoveX();
            if (!movementInputLogged && Mathf.Abs(horizontalInput) >= 0.25f)
            {
                movementInputLogged = true;
                LocalPlayerInputBinding activeBinding = InputBinding;
                Debug.Log(
                    $"[PICO PLAYER INPUT ACTIVE] stage={stageManager?.CurrentStageId ?? "unknown"} "
                    + $"player={name} input={horizontalInput:0.###} "
                    + $"device={(activeBinding != null ? activeBinding.Kind.ToString() : "none")} "
                    + $"deviceName={(activeBinding != null ? activeBinding.DeviceDisplayName : "none")} "
                    + $"inputSuppressed={(activeBinding != null && activeBinding.GameplayInputSuppressed)}");
            }
            UpdateFacing();
            UpdateTurtleAbilityInput();

            // A cat/bird carrier owns the carried body's translation. Keep the
            // turtle shell/turn inputs above available, but never let the
            // carried character add jump or glide velocity to the carrier.
            if (friendCarried)
            {
                horizontalInput = 0f;
                scriptedJumpPressed = false;
                lastJumpPressedAt = -100f;
                return;
            }

            bool jumpPressed;
            if (scriptedInputEnabled)
            {
                jumpPressed = scriptedJumpPressed;
                scriptedJumpPressed = false;
            }
            else
            {
                jumpPressed = ReadLocalJumpPressed();
            }

            if (jumpPressed)
            {
                lastJumpPressedAt = Time.time;
            }
        }

        private void FixedUpdate()
        {
            using var boundedTiming = BoundedFrameTimings.Measure(BoundedFrameTimings.Area.PlayerFixed);
            if (friendCarried)
            {
                StopBirdGlideAudio();
                UpdateWallJumpTrajectoryPreview();
                return;
            }

            bool groundedBeforeProbe = IsGrounded;
            float verticalSpeedBeforeProbe = rb.linearVelocity.y;
            UpdateGrounded();
            PlayLandingSound(groundedBeforeProbe, verticalSpeedBeforeProbe);
            UpdateWallContact();
            Move();
            MonitorMovementStall();
            PlayMovementSound();
            ApplyAirAbility();
            TryJump();
            ApplyJumpLoadProtection();
            UpdateWallJumpTrajectoryPreview();
        }

        public void NotifyStageUpdraft(float liftSpeed)
        {
            if (!controlsEnabled || friendCarried || rb == null
                || rb.bodyType != RigidbodyType2D.Dynamic)
                return;

            bool isBird = canGlide
                || currentSpecies == DrawManager.Species.Bird
                || (bodyBuilder != null && bodyBuilder.BuiltSpecies == DrawManager.Species.Bird)
                || (abilityController != null
                    && abilityController.CurrentProfile.Species == DrawManager.Species.Bird);
            if (!isBird) return;

            bool riseHeld = scriptedInputEnabled ? scriptedJumpHeld : ReadLocalJumpHeld();
            float nextY = rb.linearVelocity.y;
            if (riseHeld)
            {
                // Wind only adds lift. Never lower an existing jump velocity.
                nextY = Mathf.Max(nextY, Mathf.Max(3.2f, liftSpeed));
                IsGrounded = false;
            }
            else if (nextY < -0.75f)
            {
                nextY = -0.75f;
            }
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, nextY);
        }

        public void SetControlsEnabled(bool enabled)
        {
            if (enabled && IsInactiveSharedLocalPlayer())
            {
                enabled = false;
            }

            // Stage-specific countdown/challenge controllers can refresh their
            // control gate every frame. In offline two-character play those
            // controllers may also ask the inactive character to enable itself;
            // IsInactiveSharedLocalPlayer correctly rejects that request above.
            // Re-applying the already-disabled state must not erase physics
            // velocity, though: an inactive character can still be carried and
            // thrown by the active character. Otherwise Player 2 loses its
            // horizontal throw velocity every frame while Player 1 is active.
            if (controlsEnabled == enabled)
            {
                return;
            }

            controlsEnabled = enabled;
            if (!enabled)
            {
                StopBirdGlideAudio();
                horizontalInput = 0f;
                SetTurtleShellState(false);
                SetTurtleRotation(false, true);
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }
        }

        private bool IsInactiveSharedLocalPlayer()
        {
            if (scriptedInputEnabled)
            {
                return false;
            }

            if (stageManager == null)
            {
                stageManager = Object.FindFirstObjectByType<StageManager>();
            }

            return stageManager != null && stageManager.ShouldBlockSharedLocalInput(this);
        }

        public void SetFriendCarried(bool carried)
        {
            friendCarried = carried;
            if (!carried)
            {
                humanCarryStruggling = false;
                return;
            }

            horizontalInput = 0f;
            scriptedJumpPressed = false;
            lastJumpPressedAt = -100f;
            wallJumpControlLockUntil = -100f;
            wallJumpMomentumUntil = -100f;
            StopBirdGlideAudio();
        }

        public void RecoverAfterCarryRelease()
        {
            friendCarried = false;
            humanCarryStruggling = false;
            bodyColliderCache = null;
            IsGrounded = false;
            if (rb == null || !rb.simulated || rb.bodyType != RigidbodyType2D.Dynamic)
            {
                return;
            }

            rb.WakeUp();
            if (rb.gravityScale > 0f && Mathf.Abs(rb.linearVelocity.y) < 0.05f)
            {
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, -0.35f);
            }
        }

        public void SetHumanCarryStruggling(bool active)
        {
            humanCarryStruggling = active;
        }

        public void ResetMotion()
        {
            // A carry owner can retain the managed wrapper briefly after an
            // online avatar's native Unity object has been destroyed. Calling
            // GetComponent on that wrapper throws during disconnect/teardown.
            if (this == null) return;
            bool preserveHeldTurtleShell = currentSpecies == DrawManager.Species.Turtle
                && controlsEnabled
                && !scriptedInputEnabled
                && ReadLocalJumpHeld();
            // Online body rebuilds can destroy the old Rigidbody2D one frame
            // before carry cleanup releases its cached PlayerController2D.
            // Motion reset must still clear controller state without touching
            // that destroyed native component.
            if (rb == null)
            {
                rb = GetComponent<Rigidbody2D>();
            }
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.angularVelocity = 0f;
            }
            horizontalInput = 0f;
            lastJumpPressedAt = -100f;
            scriptedJumpPressed = false;
            weaponRecoilMomentumUntil = -100f;
            dynamiteMomentumUntil = -100f;
            environmentalWindUntil = -100f;
            environmentalWindVelocity = Vector2.zero;
            wallJumpControlLockUntil = -100f;
            wallJumpMomentumUntil = -100f;
            wallJumpSourceSide = 0;
            isTouchingSlimeWall = false;
            lastWallSide = 0;
            temporarySpeedMultiplier = 1f;
            temporarySpeedRemaining = 0f;
            GetComponent<PlayerSpeedBoostEffect>()?.Clear();
            if (!preserveHeldTurtleShell)
            {
                SetTurtleShellState(false);
            }
            SetTurtleRotation(false, true);
        }

        public void RestoreGameplayPhysicsState()
        {
            if (rb == null)
            {
                rb = GetComponent<Rigidbody2D>();
                if (rb == null) return;
            }

            bool hadInvalidGameplayState = !rb.simulated
                || rb.bodyType != gameplayBodyType
                || (rb.constraints & (RigidbodyConstraints2D.FreezePositionX
                    | RigidbodyConstraints2D.FreezePositionY)) != 0;
            bool previousSimulated = rb.simulated;
            RigidbodyType2D previousBodyType = rb.bodyType;
            RigidbodyConstraints2D previousConstraints = rb.constraints;
            movementDiagnosticStartedAt = -1f;
            movementInputLogged = false;
            rb.simulated = true;
            rb.bodyType = gameplayBodyType;
            rb.gravityScale = gameplayGravityScale;
            // Restoring only freezeRotation preserves stale FreezePositionX/Y
            // bits. A previous carry/challenge/redraw state can therefore leave
            // the player producing walk velocity and animation while the body is
            // permanently pinned to one coordinate. Gameplay never freezes
            // translation, so restore the complete authored constraint set.
            rb.constraints = gameplayFreezeRotation
                ? RigidbodyConstraints2D.FreezeRotation
                : RigidbodyConstraints2D.None;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.WakeUp();
            LocalPlayerInputBinding readyBinding = InputBinding;
            Debug.Log(
                $"[PICO PLAYER PHYSICS READY] stage={stageManager?.CurrentStageId ?? "unknown"} "
                + $"player={name} device={(readyBinding != null ? readyBinding.Kind.ToString() : "none")} "
                + $"deviceName={(readyBinding != null ? readyBinding.DeviceDisplayName : "none")} "
                + $"position={rb.position} simulated={rb.simulated} bodyType={rb.bodyType} "
                + $"constraints={rb.constraints} gravity={rb.gravityScale:0.###}");
            if (hadInvalidGameplayState)
            {
                Debug.LogWarning(
                    $"[PICO PLAYER PHYSICS RECOVERY] player={name} "
                    + $"simulated={previousSimulated}->{rb.simulated} "
                    + $"bodyType={previousBodyType}->{rb.bodyType} "
                    + $"constraints={previousConstraints}->{rb.constraints}");
            }
        }

        private void MonitorMovementStall()
        {
            if (!controlsEnabled || friendCarried || rb == null
                || Mathf.Abs(horizontalInput) < 0.25f || Time.timeScale <= 0f)
            {
                movementDiagnosticStartedAt = -1f;
                return;
            }

            if (movementDiagnosticStartedAt < 0f)
            {
                movementDiagnosticStartedAt = Time.unscaledTime;
                movementDiagnosticStartPosition = rb.position;
                return;
            }

            if (Time.unscaledTime - movementDiagnosticStartedAt < 0.65f) return;
            Vector2 displacement = rb.position - movementDiagnosticStartPosition;
            if (Mathf.Abs(displacement.x) < 0.025f
                && Time.unscaledTime >= nextMovementDiagnosticLogAt)
            {
                LocalPlayerInputBinding binding = InputBinding;
                Debug.LogWarning(
                    $"[PICO PLAYER MOVEMENT STALLED] stage={stageManager?.CurrentStageId ?? "unknown"} "
                    + $"player={name} input={horizontalInput:0.###} "
                    + $"device={(binding != null ? binding.Kind.ToString() : "none")} "
                    + $"deviceName={(binding != null ? binding.DeviceDisplayName : "none")} "
                    + $"inputSuppressed={(binding != null && binding.GameplayInputSuppressed)} "
                    + $"position={rb.position} transform={transform.position} "
                    + $"velocity={rb.linearVelocity} displacement={displacement} "
                    + $"simulated={rb.simulated} bodyType={rb.bodyType} "
                    + $"constraints={rb.constraints} awake={rb.IsAwake()} "
                    + $"grounded={IsGrounded} controls={controlsEnabled} carried={friendCarried} "
                    + $"timeScale={Time.timeScale:0.###}");
                nextMovementDiagnosticLogAt = Time.unscaledTime + 2f;
            }
            movementDiagnosticStartedAt = Time.unscaledTime;
            movementDiagnosticStartPosition = rb.position;
        }

        private void UpdateTurtleAbilityInput()
        {
            if (currentSpecies != DrawManager.Species.Turtle)
            {
                SetTurtleShellState(false);
                SetTurtleRotation(false);
                return;
            }

            SetTurtleShellState(scriptedInputEnabled ? scriptedJumpHeld : ReadLocalJumpHeld());
            SetTurtleRotation(scriptedInputEnabled ? scriptedTurtleTurnHeld : ReadLocalAbilityHeld());
            if (turtleShelled)
            {
                horizontalInput = 0f;
            }
        }

        private void SetTurtleShellState(bool active)
        {
            if (turtleShelled == active)
            {
                return;
            }

            turtleShelled = active;
            bodyBuilder?.SetTurtleShellPose(active);
            GameSfx.PlayAt(active ? SfxId.TurtleShellEnter : SfxId.TurtleShellExit, transform.position);
        }

        private void SetTurtleRotation(bool active, bool forceReset = false)
        {
            float targetRotation = active && currentSpecies == DrawManager.Species.Turtle
                ? -90f * facingDirection
                : 0f;
            if (turtleTurnHeld == active
                && (rb == null || Mathf.Abs(Mathf.DeltaAngle(rb.rotation, targetRotation)) <= 0.01f))
            {
                return;
            }

            bool previousTurnHeld = turtleTurnHeld;
            turtleTurnHeld = active;
            if (rb != null)
            {
                Bounds beforeRotationBounds = default;
                bool preserveGroundContact = !forceReset && IsGrounded && TryGetBodyBounds(out beforeRotationBounds);
                float previousRotation = rb.rotation;
                Vector2 previousPosition = rb.position;
                float rotationDelta = Mathf.DeltaAngle(rb.rotation, targetRotation);
                rb.rotation = targetRotation;
                rb.angularVelocity = 0f;
                Physics2D.SyncTransforms();
                if (preserveGroundContact && TryGetBodyBounds(out Bounds afterRotationBounds))
                {
                    // F turns the complete drawing. With a long head, rotating
                    // around the player's origin can otherwise put the new lowest
                    // point deep below the floor. Preserve the pre-turn contact
                    // height so the head rests on the floor instead of entering it.
                    float bottomCorrection = beforeRotationBounds.min.y - afterRotationBounds.min.y;
                    if (Mathf.Abs(bottomCorrection) > 0.0001f)
                    {
                        rb.position += Vector2.up * bottomCorrection;
                        transform.position = rb.position;
                        Physics2D.SyncTransforms();
                    }
                }
                if (!forceReset && Mathf.Abs(rotationDelta) > 0.01f && HasDeepTurtleRotationOverlap())
                {
                    // There is no valid way to turn a long neck inside a gap that
                    // is shorter than the rotated drawing. Reject the turn instead
                    // of letting the physics solver tunnel it through the ceiling.
                    rb.rotation = previousRotation;
                    rb.position = previousPosition;
                    transform.position = previousPosition;
                    rb.angularVelocity = 0f;
                    turtleTurnHeld = previousTurnHeld;
                    Physics2D.SyncTransforms();
                    return;
                }
                // Rotate carried grains only after the new pose has been accepted.
                if (Mathf.Abs(rotationDelta) >= 45f)
                {
                    GetComponent<StageGrainCarrier>()?.RotateCarriedParticles(
                        rb.position,
                        rotationDelta);
                }
            }
        }

        private bool HasDeepTurtleRotationOverlap()
        {
            Collider2D[] bodyColliders = GetComponentsInChildren<Collider2D>(true);
            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(groundLayer);
            filter.useTriggers = false;
            List<Collider2D> overlaps = new List<Collider2D>();
            for (int i = 0; i < bodyColliders.Length; i++)
            {
                Collider2D bodyCollider = bodyColliders[i];
                if (!BodyBuilder.IsTerrainBodyCollider(bodyCollider)) continue;
                overlaps.Clear();
                bodyCollider.Overlap(filter, overlaps);
                for (int hitIndex = 0; hitIndex < overlaps.Count; hitIndex++)
                {
                    Collider2D hit = overlaps[hitIndex];
                    if (hit == null || hit.isTrigger || hit.transform.IsChildOf(transform)) continue;
                    if (hit.GetComponentInParent<PlayerController2D>() != null) continue;
                    PlatformEffector2D effector = hit.GetComponentInParent<PlatformEffector2D>();
                    if (effector != null && effector.useOneWay) continue;
                    StageEditorObject marker = hit.GetComponentInParent<StageEditorObject>();
                    if (marker != null && (marker.type == StageObjectType.OneWayPlatform
                        || marker.type == StageObjectType.MovingOneWayPlatform
                        || marker.type == StageObjectType.EscortPlayerOneWayFloor)) continue;
                    ColliderDistance2D distance = bodyCollider.Distance(hit);
                    if (distance.isOverlapped && distance.distance < -0.04f) return true;
                }
            }
            return false;
        }

        private void UpdateGrounded()
        {
            groundedOnIce = false;
            groundedOnRaceIce = false;
            shelledTurtleSupport = null;
            gauntletGroundSupport = null;
            groundNormal = Vector2.up;
            IsGrounded = TryGetBodyBounds(out Bounds bodyBounds) && TryFindGroundSupport(bodyBounds, out groundNormal);
            if (IsGrounded)
            {
                lastGroundedAt = Time.time;
            }
        }

        // Include the drawing, but not a carried box/teammate/vehicle with its
        // own rigidbody. These can temporarily be parented below this player.
        public bool TryGetCameraBounds(out Bounds bodyBounds)
        {
            if (bodyBuilder == null) bodyBuilder = GetComponent<BodyBuilder>();
            if (bodyBuilder != null && bodyBuilder.TryGetCameraDrawingBounds(out bodyBounds)) return true;
            if (bodyColliderCache == null) bodyColliderCache = GetComponentsInChildren<Collider2D>();
            Rigidbody2D ownBody = rb != null ? rb : GetComponent<Rigidbody2D>();
            bodyBounds = new Bounds(transform.position, Vector3.zero);
            bool found = false;
            foreach (Collider2D collider in bodyColliderCache)
            {
                if (!BodyBuilder.IsTerrainBodyCollider(collider) || collider.attachedRigidbody != ownBody
                    || !collider.transform.IsChildOf(transform)) continue;
                Bounds visibleBounds = GetCameraColliderBounds(collider);
                if (!found) { bodyBounds = visibleBounds; found = true; }
                else bodyBounds.Encapsulate(visibleBounds);
            }
            return found;
        }

        internal static Bounds GetCameraColliderBounds(Collider2D collider)
        {
            // Physics bounds can lag the rendered Transform when interpolation
            // or a mounted/carried avatar suspends Rigidbody simulation.
            Vector2 size;
            if (collider is CapsuleCollider2D capsule) size = capsule.size;
            else if (collider is BoxCollider2D box) size = box.size + Vector2.one * (box.edgeRadius * 2f);
            else if (collider is CircleCollider2D circle) size = Vector2.one * (circle.radius * 2f);
            else return collider.bounds;
            Vector2 center = collider.offset, half = size * .5f;
            Matrix4x4 matrix = collider.transform.localToWorldMatrix;
            Bounds bounds = new Bounds(matrix.MultiplyPoint3x4(center - half), Vector3.zero);
            bounds.Encapsulate(matrix.MultiplyPoint3x4(center + half));
            bounds.Encapsulate(matrix.MultiplyPoint3x4(new Vector2(center.x - half.x, center.y + half.y)));
            bounds.Encapsulate(matrix.MultiplyPoint3x4(new Vector2(center.x + half.x, center.y - half.y)));
            return bounds;
        }

        private bool TryGetBodyBounds(out Bounds bodyBounds)
        {
            Collider2D[] colliders = bodyColliderCache;
            if (colliders == null)
            {
                colliders = GetComponentsInChildren<Collider2D>();
                bodyColliderCache = colliders;
            }
            bool hasBounds = false;
            bodyBounds = new Bounds(transform.position, Vector3.zero);

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D current = colliders[i];
                if (!BodyBuilder.IsTerrainBodyCollider(current))
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bodyBounds = current.bounds;
                    hasBounds = true;
                }
                else
                {
                    bodyBounds.Encapsulate(current.bounds);
                }
            }

            return hasBounds;
        }

        private void Move()
        {
            if (Time.fixedTime < weaponRecoilMomentumUntil || Time.fixedTime < dynamiteMomentumUntil)
            {
                return;
            }
            if (Time.fixedTime < wallJumpControlLockUntil)
            {
                rb.linearVelocity = new Vector2(wallJumpLockedVelocityX, rb.linearVelocity.y);
                return;
            }

            if (Time.fixedTime < wallJumpMomentumUntil)
            {
                float velocityX = rb.linearVelocity.x;
                if (Mathf.Abs(horizontalInput) <= 0.01f)
                {
                    velocityX = Mathf.MoveTowards(
                        velocityX,
                        0f,
                        slimeWallJumpAirDrag * Time.fixedDeltaTime);
                }
                else
                {
                    float desiredX = horizontalInput * Mathf.Max(
                        moveSpeed * EffectiveMoveSpeedMultiplier,
                        slimeWallJumpHorizontalSpeed);
                    bool steeringWithMomentum = Mathf.Sign(desiredX) == Mathf.Sign(velocityX);
                    if (steeringWithMomentum)
                    {
                        if (Mathf.Abs(desiredX) > Mathf.Abs(velocityX))
                        {
                            velocityX = Mathf.MoveTowards(
                                velocityX,
                                desiredX,
                                acceleration * 0.35f * Time.fixedDeltaTime);
                        }
                    }
                    else
                    {
                        velocityX = Mathf.MoveTowards(
                            velocityX,
                            desiredX,
                            acceleration * 0.12f * Time.fixedDeltaTime);
                    }
                }

                rb.linearVelocity = new Vector2(velocityX, rb.linearVelocity.y);
                return;
            }

            Vector2 currentSupportVelocity = gauntletGroundSupport != null
                ? gauntletGroundSupport.SurfaceVelocity : GetCurrentSupportVelocity();
            if (IsTurtleShelled && gauntletGroundSupport != null)
            {
                rb.linearVelocity = new Vector2(currentSupportVelocity.x, rb.linearVelocity.y);
                return;
            }
            if (shelledTurtleSupport != null)
            {
                // The shell can't steer. Follow the floor directly so filtering
                // position snapshots over a long ride can't slide it off a switch.
                rb.linearVelocity = new Vector2(shelledTurtleSupport.SurfaceVelocity.x, rb.linearVelocity.y);
                return;
            }
            float targetSpeed = currentSupportVelocity.x
                + horizontalInput * moveSpeed * EffectiveMoveSpeedMultiplier
                + (Time.fixedTime < environmentalWindUntil ? environmentalWindVelocity.x : 0f);
            float speedDifference = targetSpeed - rb.linearVelocity.x;
            float rate;
            if (IsGrounded && groundedOnIce)
            {
                // Ice preserves momentum. Steering still works, but releasing or
                // reversing input takes time instead of stopping in one step.
                bool noInput = Mathf.Abs(horizontalInput) <= 0.01f;
                bool reversing = !noInput
                    && Mathf.Abs(rb.linearVelocity.x) > 0.05f
                    && Mathf.Sign(targetSpeed) != Mathf.Sign(rb.linearVelocity.x);
                if (groundedOnRaceIce)
                {
                    rate = noInput
                        ? deceleration * 0.006f
                        : reversing ? acceleration * 0.10f : acceleration * 0.40f;
                }
                else
                {
                    rate = noInput
                        ? deceleration * 0.015f
                        : reversing ? acceleration * 0.16f : acceleration * 0.48f;
                }
            }
            else
            {
                rate = Mathf.Abs(targetSpeed) > 0.01f ? acceleration : deceleration;
            }
            float movement = Mathf.Clamp(speedDifference, -rate * Time.fixedDeltaTime, rate * Time.fixedDeltaTime);
            Vector2 nextVelocity = new Vector2(rb.linearVelocity.x + movement, rb.linearVelocity.y);
            nextVelocity = ApplySlopeAssist(nextVelocity);
            rb.linearVelocity = nextVelocity;
        }

        private Vector2 GetCurrentSupportVelocity()
        {
            float age = Time.fixedTime - supportSampleFixedTime;
            return age >= -0.001f && age <= Time.fixedDeltaTime * 1.6f
                ? supportVelocity
                : Vector2.zero;
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            if (collision == null || collision.otherCollider == null || collision.collider == null)
            {
                return;
            }

            RecordSlimeWallContact(collision);

            if (Mathf.Abs(supportSampleFixedTime - Time.fixedTime) > 0.0001f)
            {
                supportNormalScore = float.NegativeInfinity;
            }

            Rigidbody2D otherBody = collision.rigidbody;
            int contactCount = collision.contactCount;
            for (int i = 0; i < contactCount; i++)
            {
                ContactPoint2D contact = collision.GetContact(i);
                Vector2 normal = contact.normal;
                Vector2 supportCenter = otherBody != null
                    ? otherBody.worldCenterOfMass
                    : (Vector2)collision.collider.bounds.center;
                Vector2 towardThisBody = rb.worldCenterOfMass - supportCenter;
                if (Vector2.Dot(normal, towardThisBody) < 0f)
                {
                    normal = -normal;
                }

                if (normal.y < 0.35f || normal.y <= supportNormalScore)
                {
                    continue;
                }

                supportNormalScore = normal.y;
                supportBody = otherBody != rb ? otherBody : null;
                StageConveyorBelt conveyor = collision.collider.GetComponentInParent<StageConveyorBelt>();
                DirectionalMovingPlatform directionalPlatform =
                    collision.collider.GetComponentInParent<DirectionalMovingPlatform>();
                AutomaticMovingPlatform automaticPlatform =
                    collision.collider.GetComponentInParent<AutomaticMovingPlatform>();
                StageMovingGauntletPlatform gauntletPlatform =
                    collision.collider.GetComponentInParent<StageMovingGauntletPlatform>();
                Vector2 bodySupportVelocity = otherBody != null && otherBody != rb
                    ? otherBody.GetPointVelocity(contact.point)
                    : Vector2.zero;
                if (gauntletPlatform != null)
                    supportVelocity = gauntletPlatform.SurfaceVelocity;
                else if (conveyor != null)
                    supportVelocity = conveyor.SurfaceVelocity;
                else if (directionalPlatform != null
                    && directionalPlatform.SurfaceVelocity.sqrMagnitude > 0.0001f)
                    supportVelocity = directionalPlatform.SurfaceVelocity;
                else if (automaticPlatform != null
                    && automaticPlatform.SurfaceVelocity.sqrMagnitude > 0.0001f)
                    supportVelocity = automaticPlatform.SurfaceVelocity;
                else
                    supportVelocity = bodySupportVelocity;
                supportSampleFixedTime = Time.fixedTime;
            }
        }

        private Vector2 ApplySlopeAssist(Vector2 velocity)
        {
            if (!IsGrounded || Mathf.Abs(horizontalInput) <= 0.01f || groundNormal.y <= 0.2f)
            {
                return velocity;
            }

            float slopeAngle = Vector2.Angle(groundNormal, Vector2.up);
            if (slopeAngle <= 1f || slopeAngle > slopeAssistMaxAngle)
            {
                return velocity;
            }

            Vector2 tangent = new Vector2(groundNormal.y, -groundNormal.x).normalized;
            if (Mathf.Sign(tangent.x) != Mathf.Sign(horizontalInput))
            {
                tangent = -tangent;
            }

            if (tangent.y <= 0f)
            {
                return velocity;
            }

            float slopeY = Mathf.Abs(velocity.x) * (tangent.y / Mathf.Max(Mathf.Abs(tangent.x), 0.1f));
            return new Vector2(velocity.x, Mathf.Max(velocity.y, slopeY));
        }

        private bool TryFindGroundSupport(Bounds bodyBounds, out Vector2 normal)
        {
            normal = Vector2.up;
            const float rayStartAboveFeet = 0.12f;
            // A short foot ray still sees the floor when the old overlap box
            // misses it. Keep the same maximum gap below the feet.
            float groundDistance = Mathf.Min(slopeProbeDistance,
                rayStartAboveFeet + groundProbePadding + groundCheckSize.y * 0.5f);
            float probeWidth = Mathf.Max(groundCheckSize.x, bodyBounds.size.x * (slimMode ? 0.45f : 0.75f));
            float y = bodyBounds.min.y + rayStartAboveFeet;
            Vector2[] origins =
            {
                new Vector2(bodyBounds.center.x, y),
                new Vector2(bodyBounds.min.x + Mathf.Max(0.08f, probeWidth * 0.2f), y),
                new Vector2(bodyBounds.max.x - Mathf.Max(0.08f, probeWidth * 0.2f), y)
            };

            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < origins.Length; i++)
            {
                int hitCount = Physics2D.Raycast(
                    origins[i],
                    Vector2.down,
                    groundContactFilter,
                    groundRayResults,
                    groundDistance);
                for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
                {
                    RaycastHit2D hit = groundRayResults[hitIndex];
                    // A downward ray that starts inside a wall reports a
                    // zero-distance hit with an artificial upward normal, so it
                    // must not refresh floor jump/coyote time.
                    if (hit.collider == null
                        || hit.collider.attachedRigidbody == rb
                        || hit.distance <= 0.001f
                        || hit.normal.y <= 0.2f)
                    {
                        continue;
                    }

                    if (!CanUseAsGround(hit.collider, origins[i]))
                    {
                        continue;
                    }

                    StageIceSurface iceSurface = hit.collider.GetComponentInParent<StageIceSurface>();
                    bool hitIce = iceSurface != null && iceSurface.enabled;
                    StageEditorObject iceMarker = hit.collider.GetComponentInParent<StageEditorObject>();
                    bool hitRaceIce = hitIce && iceMarker != null
                        && !string.IsNullOrEmpty(iceMarker.objectId)
                        && iceMarker.objectId.StartsWith("10-1-lane-", System.StringComparison.Ordinal);
                    // An ice overlay may deliberately share the exact surface
                    // height of its base floor. Treat coplanar hits as the same
                    // support so the ice works without raising the character.
                    if (hit.distance > bestDistance + 0.01f) continue;
                    if (hit.distance >= bestDistance)
                    {
                        if (hitIce) groundedOnIce = true;
                        if (hitRaceIce) groundedOnRaceIce = true;
                        continue;
                    }

                    bool nearlySameSurface = bestDistance - hit.distance <= 0.01f;
                    bestDistance = hit.distance;
                    normal = hit.normal;
                    if (IsTurtleShelled)
                        shelledTurtleSupport = hit.rigidbody != null ? hit.rigidbody.GetComponent<DirectionalMovingPlatform>() : null;
                    gauntletGroundSupport = hit.rigidbody != null
                        ? hit.rigidbody.GetComponent<StageMovingGauntletPlatform>() : null;
                    groundedOnIce = hitIce || nearlySameSurface && groundedOnIce;
                    groundedOnRaceIce = hitRaceIce || nearlySameSurface && groundedOnRaceIce;
                }
            }

            if (float.IsPositiveInfinity(bestDistance))
            {
                normal = Vector2.up;
                return false;
            }

            normal = normal.normalized;
            return true;
        }

        private void UpdateFacing()
        {
            if (Mathf.Abs(horizontalInput) <= 0.01f)
            {
                return;
            }

            int nextDirection = horizontalInput < 0f ? -1 : 1;
            if (nextDirection == facingDirection)
            {
                return;
            }

            facingDirection = nextDirection;
            bodyBuilder?.SetFacingDirection(facingDirection);
        }

        private void TryJump()
        {
            bool canUseCoyoteTime = Time.time - lastGroundedAt <= coyoteTime;
            bool hasBufferedJump = Time.time - lastJumpPressedAt <= jumpBufferTime;

            // Stage 15-3 uses swimming-like movement. This override deliberately
            // runs before wall/floor checks so every press gives a small impulse,
            // while repeated presses are capped instead of launching the body.
            if (stageAirJumpStrength > 0f && hasBufferedJump)
            {
                float nextY = Mathf.Clamp(
                    Mathf.Max(0f, rb.linearVelocity.y) + stageAirJumpStrength,
                    stageAirJumpStrength,
                    stageAirJumpStrength * 2.2f);
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, nextY);
                PlayJumpSound();
                lastJumpPressedAt = -100f;
                lastGroundedAt = -100f;
                jumpProtectionUntil = -100f;
                IsGrounded = false;
                return;
            }

            bool canWallJump = HasSlimeWallGrip()
                && lastWallSide != 0
                && isTouchingSlimeWall;
            if (hasBufferedJump && canWallJump)
            {
                float wallTakeoffVelocity = Mathf.Max(
                    slimeWallJumpVerticalSpeed,
                    jumpVelocity * jumpMultiplier * jumpVelocityMultiplier);
                float horizontalSpeed = Mathf.Max(
                    slimeWallJumpHorizontalSpeed,
                    moveSpeed * EffectiveMoveSpeedMultiplier * 2.9f);
                float launchDirection = -lastWallSide;
                wallJumpSourceSide = lastWallSide;
                wallJumpLockedVelocityX = launchDirection * horizontalSpeed;
                wallJumpControlLockUntil = Time.fixedTime + slimeWallJumpControlLockDuration;
                wallJumpMomentumUntil = Time.fixedTime + slimeWallJumpMomentumDuration;
                rb.linearVelocity = new Vector2(wallJumpLockedVelocityX, wallTakeoffVelocity);
                facingDirection = launchDirection < 0f ? -1 : 1;
                bodyBuilder?.SetFacingDirection(facingDirection);
                GameSfx.PlayAt(SfxId.SlimeRelease, transform.position);
                PlayJumpSound();
                // Wall-jump vertical motion must be a pure gravity arc. The
                // regular load-protection correction is only for floor jumps.
                jumpProtectionUntil = -100f;
                lastJumpPressedAt = -100f;
                lastGroundedAt = -100f;
                lastWallSide = 0;
                return;
            }

            if (!canUseCoyoteTime || !hasBufferedJump)
            {
                return;
            }

            float takeoffVelocity = jumpVelocity * jumpMultiplier * jumpVelocityMultiplier;
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, takeoffVelocity);
            PlayJumpSound();
            BeginJumpLoadProtection(takeoffVelocity);
            CarrySupportedPlayersWithJump(takeoffVelocity);
            lastJumpPressedAt = -100f;
            lastGroundedAt = -100f;
        }

        private void BeginJumpLoadProtection(float takeoffVelocity)
        {
            protectedJumpVelocity = takeoffVelocity;
            jumpProtectionStartedAt = Time.fixedTime;
            jumpProtectionUntil = Time.fixedTime + 0.1f;
        }

        private void ApplyJumpLoadProtection()
        {
            if (Time.fixedTime > jumpProtectionUntil)
            {
                return;
            }

            float elapsed = Mathf.Max(0f, Time.fixedTime - jumpProtectionStartedAt);
            float expectedVelocity = protectedJumpVelocity
                + Physics2D.gravity.y * rb.gravityScale * elapsed;
            if (rb.linearVelocity.y < expectedVelocity)
            {
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, expectedVelocity);
            }
        }

        private void CarrySupportedPlayersWithJump(float takeoffVelocity)
        {
            PlayerController2D[] players = Object.FindObjectsByType<PlayerController2D>(FindObjectsSortMode.None);
            bool[] launched = new bool[players.Length];
            for (int i = 0; i < players.Length; i++)
            {
                launched[i] = players[i] == this;
            }

            // Repeat so a stack of three or more characters is carried from the
            // bottom upward, not only the character touching this body directly.
            for (int pass = 0; pass < players.Length; pass++)
            {
                bool changed = false;
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerController2D passenger = players[i];
                    if (passenger == null || launched[i])
                    {
                        continue;
                    }

                    for (int supportIndex = 0; supportIndex < players.Length; supportIndex++)
                    {
                        PlayerController2D support = players[supportIndex];
                        if (!launched[supportIndex]
                            || support == null
                            || !passenger.IsCurrentlySupportedBy(support.rb))
                        {
                            continue;
                        }

                        passenger.rb.linearVelocity = new Vector2(
                            passenger.rb.linearVelocity.x,
                            Mathf.Max(passenger.rb.linearVelocity.y, takeoffVelocity));
                        passenger.BeginJumpLoadProtection(takeoffVelocity);
                        launched[i] = true;
                        changed = true;
                        break;
                    }
                }

                if (!changed)
                {
                    break;
                }
            }
        }

        private bool IsCurrentlySupportedBy(Rigidbody2D candidate)
        {
            if (candidate == null || supportBody != candidate)
            {
                return false;
            }

            float age = Time.fixedTime - supportSampleFixedTime;
            return age >= -0.001f && age <= Time.fixedDeltaTime * 1.6f;
        }

        private void ApplyAirAbility()
        {
            if (remoteActionStateEnabled && !controlsEnabled)
            {
                UpdateBirdGlideAudio(remoteGliding);
                wasGliding = remoteGliding;
                if (remoteWallSticking != wasWallSticking)
                {
                    GameSfx.PlayAt(remoteWallSticking ? SfxId.SlimeStick : SfxId.SlimeRelease, transform.position);
                }
                wasWallSticking = remoteWallSticking;
                return;
            }

            bool wallJumping = Time.fixedTime < wallJumpMomentumUntil;
            bool reachedOppositeWall = wallJumping
                && wallJumpSourceSide != 0
                && lastWallSide == -wallJumpSourceSide
                && isTouchingSlimeWall;
            if (reachedOppositeWall)
            {
                wallJumpControlLockUntil = -100f;
                wallJumpMomentumUntil = -100f;
                wallJumpSourceSide = 0;
                wallJumping = false;
            }

            bool isBuiltAsBird = bodyBuilder == null
                ? currentSpecies == DrawManager.Species.Bird
                : bodyBuilder.BuiltSpecies == DrawManager.Species.Bird;
            bool gliding = !IsGrounded
                && !wallJumping
                && controlsEnabled
                && canGlide
                && currentSpecies == DrawManager.Species.Bird
                && isBuiltAsBird
                && (scriptedInputEnabled ? scriptedJumpHeld : ReadLocalJumpHeld())
                && rb.linearVelocity.y + Physics2D.gravity.y * rb.gravityScale * Time.fixedDeltaTime < currentGlideFallSpeed;
            if (gliding)
            {
                // Physics adds gravity after FixedUpdate. Compensate that step
                // so the resulting fall speed matches the wing-ink limit.
                float gravityStep = Physics2D.gravity.y * rb.gravityScale * Time.fixedDeltaTime;
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, currentGlideFallSpeed - gravityStep);
            }
            UpdateBirdGlideAudio(gliding);
            wasGliding = gliding;

            bool wallSticking = !wallJumping
                && HasSlimeWallGrip()
                && isTouchingSlimeWall
                && rb.linearVelocity.y <= 0.1f;
            if (wallSticking)
            {
                rb.linearVelocity = new Vector2(
                    rb.linearVelocity.x,
                    Mathf.Max(rb.linearVelocity.y, currentSlimeWallSlideSpeed));
            }
            if (wallSticking != wasWallSticking)
            {
                GameSfx.PlayAt(wallSticking ? SfxId.SlimeStick : SfxId.SlimeRelease, transform.position);
            }
            wasWallSticking = wallSticking;
        }

        private void UpdateBirdGlideAudio(bool gliding)
        {
            if (!gliding)
            {
                StopBirdGlideAudio();
                return;
            }

            if (birdGlideAudioSource == null)
            {
                SfxDefinition definition = SfxCatalog.Get(SfxId.BirdGlideLoop);
                AudioClip clip = Resources.Load<AudioClip>(definition.ResourcePath);
                if (clip == null)
                {
                    return;
                }

                GameObject audioObject = new GameObject("Bird Glide Audio");
                audioObject.transform.SetParent(transform, false);
                birdGlideAudioSource = audioObject.AddComponent<AudioSource>();
                birdGlideAudioSource.playOnAwake = false;
                birdGlideAudioSource.loop = true;
                birdGlideAudioSource.clip = clip;
                birdGlideAudioSource.spatialBlend = 0.55f;
                birdGlideAudioSource.pitch = 0.9f;
                birdGlideAudioSource.dopplerLevel = 0f;
            }

            SfxDefinition glide = SfxCatalog.Get(SfxId.BirdGlideLoop);
            birdGlideAudioSource.volume = Mathf.Clamp01(
                glide.Volume * GameSfx.MasterVolume * 0.55f);
            if (!birdGlideAudioSource.isPlaying)
            {
                if (!wasGliding)
                {
                    GameSfx.PlayAt(SfxId.BirdFlap, transform.position, 0.7f);
                }
                birdGlideAudioSource.Play();
            }
        }

        private void StopBirdGlideAudio()
        {
            if (birdGlideAudioSource != null && birdGlideAudioSource.isPlaying)
            {
                birdGlideAudioSource.Stop();
            }
            wasGliding = false;
        }

        private void PlayJumpSound(bool trackEvent = true)
        {
            SfxId id = currentSpecies switch
            {
                DrawManager.Species.Cat => SfxId.CatJump,
                DrawManager.Species.Bird => SfxId.BirdFlap,
                DrawManager.Species.Turtle => SfxId.TurtleJump,
                _ => SfxId.PlayerJump
            };
            GameSfx.PlayAt(id, transform.position);
            if (trackEvent) jumpEventSequence++;
        }

        private void PlayLandingSound(bool groundedBeforeProbe, float verticalSpeedBeforeProbe)
        {
            if (groundedBeforeProbe || !IsGrounded)
            {
                return;
            }

            SfxId id = currentSpecies == DrawManager.Species.Turtle
                ? SfxId.TurtleLand
                : verticalSpeedBeforeProbe < -11f ? SfxId.PlayerLandHard : SfxId.PlayerLandSoft;
            GameSfx.PlayAt(id, transform.position);
            lastLandingWasHard = verticalSpeedBeforeProbe < -11f;
            landingEventSequence++;
        }

        private void PlayLandingSound(bool hardLanding, bool trackEvent)
        {
            SfxId id = currentSpecies == DrawManager.Species.Turtle
                ? SfxId.TurtleLand
                : hardLanding ? SfxId.PlayerLandHard : SfxId.PlayerLandSoft;
            GameSfx.PlayAt(id, transform.position);
            if (trackEvent)
            {
                lastLandingWasHard = hardLanding;
                landingEventSequence++;
            }
        }

        private void PlayMovementSound()
        {
            bool grounded = remoteActionStateEnabled && !controlsEnabled ? remoteGrounded : IsGrounded;
            bool moving = remoteActionStateEnabled && !controlsEnabled || Mathf.Abs(horizontalInput) >= 0.2f;
            if (groundedOnRaceIce || !grounded || !moving || Mathf.Abs(rb.linearVelocity.x) < 0.5f || Time.time < nextFootstepTime)
            {
                return;
            }

            float speedRatio = Mathf.Clamp(Mathf.Abs(rb.linearVelocity.x) / Mathf.Max(1f, moveSpeed * EffectiveMoveSpeedMultiplier), 0.35f, 1f);
            nextFootstepTime = Time.time + Mathf.Lerp(0.42f, 0.19f, speedRatio);
            GameSfx.PlayAt(currentSpecies == DrawManager.Species.Cat ? SfxId.CatRunLoop : SfxId.PlayerFootstepPaper, transform.position);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (collision == null || collision.collider == null)
            {
                return;
            }

            RecordSlimeWallContact(collision);

            PlayerController2D otherPlayer = collision.collider.GetComponentInParent<PlayerController2D>();
            if (otherPlayer != null && otherPlayer != this && transform.position.y > otherPlayer.transform.position.y + 0.2f)
            {
                GameSfx.PlayAt(SfxId.PlayerStacked, transform.position);
                return;
            }

            if (collision.contactCount > 0
                && collision.collider.GetComponentInParent<CarryableObject>() != null
                && Mathf.Abs(horizontalInput) > 0.2f)
            {
                GameSfx.PlayAt(SfxId.PlayerPush, collision.GetContact(0).point);
            }
        }

        private void RecordSlimeWallContact(Collision2D collision)
        {
            if (!HasSlimeWallGrip() || collision == null)
            {
                return;
            }

            for (int i = 0; i < collision.contactCount; i++)
            {
                Vector2 normal = collision.GetContact(i).normal;
                // A real side contact is more reliable than an AABB probe for
                // densely hand-drawn slime bodies. Sloped floors and ceilings
                // must not activate the wall grip.
                if (Mathf.Abs(normal.x) >= 0.55f && Mathf.Abs(normal.y) <= 0.78f)
                {
                    isTouchingSlimeWall = true;
                    lastWallSide = collision.GetContact(i).point.x >= rb.worldCenterOfMass.x ? 1 : -1;
                    return;
                }
            }
        }

        private void UpdateWallContact()
        {
            // Wall grip is deliberately not a coyote-time ability. Clear the
            // state every physics step so moving away from a wall immediately
            // disables sticking, wall jumping, and the trajectory preview.
            isTouchingSlimeWall = false;
            lastWallSide = 0;
            if (!HasSlimeWallGrip())
            {
                return;
            }

            // Read contacts from the Rigidbody itself. A hand-drawn body can own
            // dozens of child colliders, so relying only on a small overlap
            // buffer can fill it with the slime's own lines before finding the wall.
            bodyContacts.Clear();
            rb.GetContacts(bodyContacts);
            for (int i = 0; i < bodyContacts.Count; i++)
            {
                Vector2 normal = bodyContacts[i].normal;
                if (Mathf.Abs(normal.x) >= 0.55f && Mathf.Abs(normal.y) <= 0.78f)
                {
                    isTouchingSlimeWall = true;
                    lastWallSide = bodyContacts[i].point.x >= rb.worldCenterOfMass.x ? 1 : -1;
                    return;
                }
            }

            if (!TryGetBodyBounds(out Bounds bodyBounds))
            {
                return;
            }

            if (HasNearbyVerticalSurface(bodyBounds, Vector2.left)
                || HasNearbyVerticalSurface(bodyBounds, Vector2.right))
            {
                isTouchingSlimeWall = true;
            }
        }

        private bool HasSlimeWallGrip()
        {
            return canWallStick
                || (bodyBuilder != null && bodyBuilder.BuiltSpecies == DrawManager.Species.Slime);
        }

        private bool HasNearbyVerticalSurface(Bounds bodyBounds, Vector2 direction)
        {
            float sideX = direction.x < 0f
                ? bodyBounds.min.x - 0.01f
                : bodyBounds.max.x + 0.01f;
            Vector2 center = new Vector2(sideX, bodyBounds.center.y);
            Vector2 size = new Vector2(0.025f, Mathf.Max(0.45f, bodyBounds.size.y * 0.82f));
            wallOverlapResults.Clear();
            Physics2D.OverlapBox(center, size, 0f, wallContactFilter, wallOverlapResults);
            for (int i = 0; i < wallOverlapResults.Count; i++)
            {
                Collider2D hit = wallOverlapResults[i];
                if (hit != null
                    && hit.enabled
                    && !hit.isTrigger
                    && hit.attachedRigidbody != rb)
                {
                    lastWallSide = direction.x < 0f ? -1 : 1;
                    return true;
                }
            }

            return false;
        }

        private void CreateWallJumpTrajectoryPreview()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                return;
            }

            wallJumpTrajectoryMaterial = new Material(shader)
            {
                name = "Slime Wall Jump Trajectory Material"
            };
            GameObject root = new GameObject("Slime Wall Jump Trajectory");
            root.transform.SetParent(transform, false);
            wallJumpTrajectoryLines = new LineRenderer[WallJumpTrajectoryDashCount + 2];
            for (int i = 0; i < wallJumpTrajectoryLines.Length; i++)
            {
                GameObject lineObject = new GameObject(i < WallJumpTrajectoryDashCount
                    ? "Trajectory Dash " + i
                    : "Trajectory Arrow " + (i - WallJumpTrajectoryDashCount));
                lineObject.transform.SetParent(root.transform, false);
                LineRenderer line = lineObject.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.widthMultiplier = i < WallJumpTrajectoryDashCount ? 0.045f : 0.055f;
                line.numCapVertices = 2;
                line.sharedMaterial = wallJumpTrajectoryMaterial;
                line.sortingOrder = 215;
                line.enabled = false;
                wallJumpTrajectoryLines[i] = line;
            }
        }

        private void UpdateWallJumpTrajectoryPreview()
        {
            if (wallJumpTrajectoryLines == null)
            {
                return;
            }

            bool show = controlsEnabled
                && rb != null
                && rb.simulated
                && HasSlimeWallGrip()
                && lastWallSide != 0
                && isTouchingSlimeWall
                && Time.fixedTime >= wallJumpControlLockUntil;
            if (!show || !TryGetBodyBounds(out Bounds bodyBounds))
            {
                SetWallJumpTrajectoryVisible(false);
                return;
            }

            float verticalSpeed = Mathf.Max(
                slimeWallJumpVerticalSpeed,
                jumpVelocity * jumpMultiplier * jumpVelocityMultiplier);
            float horizontalSpeed = Mathf.Max(
                slimeWallJumpHorizontalSpeed,
                moveSpeed * EffectiveMoveSpeedMultiplier * 2.9f);
            Vector2 start = new Vector2(bodyBounds.center.x, bodyBounds.center.y);
            Vector2 initialVelocity = new Vector2(-lastWallSide * horizontalSpeed, verticalSpeed);
            Vector2 gravity = Physics2D.gravity * rb.gravityScale;

            Color previewColor = bodyBuilder != null
                ? Color.Lerp(bodyBuilder.PlayerColor, Color.white, 0.32f)
                : new Color(0.2f, 0.72f, 1f, 1f);
            previewColor.a = 0.28f;

            for (int i = 0; i < WallJumpTrajectoryDashCount; i++)
            {
                float dashStart = i / (float)WallJumpTrajectoryDashCount * WallJumpTrajectoryDuration;
                float dashEnd = (i + 0.58f) / WallJumpTrajectoryDashCount * WallJumpTrajectoryDuration;
                SetTrajectoryLine(
                    wallJumpTrajectoryLines[i],
                    EvaluateTrajectory(start, initialVelocity, gravity, dashStart),
                    EvaluateTrajectory(start, initialVelocity, gravity, dashEnd),
                    previewColor);
            }

            Vector2 end = EvaluateTrajectory(start, initialVelocity, gravity, WallJumpTrajectoryDuration);
            Vector2 endVelocity = initialVelocity + gravity * WallJumpTrajectoryDuration;
            Vector2 direction = endVelocity.sqrMagnitude > 0.001f ? endVelocity.normalized : Vector2.right;
            Vector2 normal = new Vector2(-direction.y, direction.x);
            const float arrowLength = 0.28f;
            SetTrajectoryLine(
                wallJumpTrajectoryLines[WallJumpTrajectoryDashCount],
                end + (-direction + normal * 0.52f) * arrowLength,
                end,
                previewColor);
            SetTrajectoryLine(
                wallJumpTrajectoryLines[WallJumpTrajectoryDashCount + 1],
                end + (-direction - normal * 0.52f) * arrowLength,
                end,
                previewColor);
        }

        private static Vector2 EvaluateTrajectory(
            Vector2 start,
            Vector2 initialVelocity,
            Vector2 gravity,
            float time)
        {
            return start + initialVelocity * time + gravity * (0.5f * time * time);
        }

        private static void SetTrajectoryLine(LineRenderer line, Vector2 start, Vector2 end, Color color)
        {
            if (line == null)
            {
                return;
            }

            line.enabled = true;
            line.startColor = color;
            line.endColor = color;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
        }

        private void SetWallJumpTrajectoryVisible(bool visible)
        {
            for (int i = 0; i < wallJumpTrajectoryLines.Length; i++)
            {
                if (wallJumpTrajectoryLines[i] != null)
                {
                    wallJumpTrajectoryLines[i].enabled = visible;
                }
            }
        }

        private bool CanUseAsGround(Collider2D hit, Vector2 probePosition)
        {
            PlatformEffector2D effector = hit != null
                ? hit.GetComponentInParent<PlatformEffector2D>()
                : null;
            if (effector == null || !effector.useOneWay)
            {
                return true;
            }

            Transform surfaceTransform = hit.transform;
            Vector2 localVelocity = surfaceTransform.InverseTransformVector(rb.linearVelocity);
            if (localVelocity.y > 0.05f)
            {
                return false;
            }

            BoxCollider2D box = hit as BoxCollider2D;
            if (box == null)
            {
                return true;
            }

            Vector2 localProbe = surfaceTransform.InverseTransformPoint(probePosition);
            float surfaceY = box.offset.y + box.size.y * 0.5f;
            float contactAllowance = Mathf.Max(0.12f, groundCheckSize.y * 0.75f);
            return localProbe.y >= surfaceY - contactAllowance;
        }

        private void OnDrawGizmosSelected()
        {
            if (groundCheck == null)
            {
                return;
            }

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(groundCheck.position, groundCheckSize);

            if (TryGetBodyBounds(out Bounds bodyBounds))
            {
                Vector2 probeCenter = new Vector2(bodyBounds.center.x, bodyBounds.min.y - groundProbePadding);
                Vector2 probeSize = new Vector2(Mathf.Max(groundCheckSize.x, bodyBounds.size.x * 0.75f), groundCheckSize.y);
                Gizmos.color = Color.green;
                Gizmos.DrawWireCube(probeCenter, probeSize);
            }
        }
    }
}
