using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    [RequireComponent(typeof(PlayerController2D))]
    [RequireComponent(typeof(PlayerAbilityController))]
    public sealed class PlayerCarryController : MonoBehaviour
    {
        [SerializeField] private PlayerController2D playerController;
        [SerializeField] private PlayerAbilityController abilityController;
        [SerializeField] private BodyBuilder bodyBuilder;
        [SerializeField] private Rigidbody2D playerBody;
        [SerializeField] private OnlineManager onlineManager;
        [SerializeField] private StageManager stageManager;
        [SerializeField] private LayerMask carryableLayerMask = ~0;
        [SerializeField] private float pickupRadius = 1.7f;
        [SerializeField] private float pickupReach = 0.9f;
        [SerializeField] private float throwSpeed = 22f;
        [SerializeField] private float armInkThrowScale = 0.0175f;
        [SerializeField] private float heldPlayerThrowMultiplier = 1.25f;
        [SerializeField] private float throwAimSpeed = 1.35f;
        [SerializeField] private float throwPreviewLength = 1.8f;
        [SerializeField] private float postThrowCollisionIgnoreTime = 0.22f;
        [SerializeField] private float postThrowCollisionRestoreTimeout = 1.2f;
        [SerializeField] private float slimeFriendAttachReach = 0.45f;

        private const float MaxHeldPlayerCarrierHorizontalSpeed = 28f;
        private const float MaxFriendCarrierUpwardSpeed = 18f;
        private const float CatScratchCooldown = 0.7f;
        private const float SlimeSpikeCooldown = 0.55f;
        private const int CarryProxyColliderThreshold = 32;

        // A hand-drawn body can contain far more than 64 segment colliders.
        // A fixed NonAlloc buffer could fill with the player's own long legs
        // before the crate underneath was returned by the physics query.
        private readonly List<Collider2D> pickupHits = new List<Collider2D>(128);
        private readonly List<Collider2D> heldColliders = new List<Collider2D>();
        private readonly HashSet<Collider2D> heldColliderSet = new HashSet<Collider2D>();
        private readonly HashSet<Collider2D> heldCarrierColliderSet = new HashSet<Collider2D>();
        private readonly List<bool> heldColliderEnabledStates = new List<bool>();
        private readonly List<bool> heldColliderTriggerStates = new List<bool>();
        private Collider2D heldPlayerCarryProxy;
        private float nextHeldProxyRefreshAt;
        private readonly List<Collider2D> heldPlayerColliderScratch = new List<Collider2D>();
        private readonly List<Collider2D> carrierColliderScratch = new List<Collider2D>();
        private readonly List<RaycastHit2D> carriedFriendCastHits = new List<RaycastHit2D>(32);
        private readonly List<Renderer> heldRenderers = new List<Renderer>();
        private readonly List<int> heldRendererSortingOrders = new List<int>();
        private readonly List<bool> heldRendererEnabledStates = new List<bool>();
        private Transform heldTransform;
        private CarryableObject heldObject;
        private PlayerController2D heldPlayerController;
        private bool heldPlayerPreviousControlsEnabled;
        private Rigidbody2D heldBody;
        private RigidbodyType2D previousBodyType;
        private float previousGravityScale;
        private bool previousFreezeRotation;
        private LineRenderer throwPreviewLine;
        private LineRenderer throwPreviewHeadA;
        private LineRenderer throwPreviewHeadB;
        private Vector2 displayedThrowDirection = Vector2.up;
        private bool hasDisplayedThrowDirection;
        private Material previewMaterial;
        private string heldOnlinePlayerId;
        private StageGimmickSyncManager gimmickSyncManager;
        private ContactFilter2D pickupContactFilter;
        private PlayerController2D slimeAttachedPlayer;
        private Rigidbody2D slimeAttachedBody;
        private Vector3 slimeAttachLocalOffset;
        private RigidbodyType2D slimePreviousBodyType;
        private bool slimePreviousSimulated;
        private float slimePreviousGravityScale;
        private bool slimePreviousFreezeRotation;
        private bool slimeAttachedTargetPreviousControlsEnabled;
        private bool slimeAttachedAsFriendCarrier;
        private string friendAttachedOnlinePlayerId;
        private Collider2D[] slimeOwnColliders = new Collider2D[0];
        private Collider2D[] slimeTargetColliders = new Collider2D[0];
        private Collider2D friendCarryProxy;
        private readonly List<Collider2D> friendCarryOriginalColliders = new List<Collider2D>();
        private readonly HashSet<Collider2D> friendCarryOriginalColliderSet = new HashSet<Collider2D>();
        private readonly List<bool> friendCarryOriginalEnabledStates = new List<bool>();
        private readonly List<bool> friendCarryOriginalTriggerStates = new List<bool>();
        private float nextFriendProxyRefreshAt;
        private bool hasAuthorizedFriendCarrierBoost;
        private float authorizedFriendCarrierUpwardSpeed;
        private bool hasFriendCarrierBoundsCache;
        private Vector3 friendCarrierBoundsLocalCenter;
        private Vector3 friendCarrierBoundsLocalSize;
        private PlayerController2D remoteSlimeVisualTarget;
        private LineRenderer slimeAttachBridge;
        private LineRenderer slimeAttachRing;
        private readonly LineRenderer[] catClawLines = new LineRenderer[5];
        private readonly LineRenderer[] birdBeakLines = new LineRenderer[2];
        private CarryableObject catClawedObject;
        private Rigidbody2D catClawedBody;
        private RigidbodyType2D catClawedPreviousBodyType;
        private float catClawedPreviousGravityScale;
        private bool catClawedPreviousFreezeRotation;
        private Vector3 catClawedLocalOffset;
        private Quaternion catClawedLocalRotation = Quaternion.identity;
        private readonly List<Collider2D> catClawedColliders = new List<Collider2D>();
        private readonly List<bool> catClawedColliderEnabledStates = new List<bool>();
        private readonly List<bool> catClawedColliderTriggerStates = new List<bool>();
        private bool scriptedSlimeAttachment;
        private bool scriptedSlimeAttachmentHeld;
        private Transform scriptedFriendTarget;
        private bool friendGrabRequiresRelease;
        private bool scriptedActionEnabled;
        private bool catScratchConsumesHold;
        private float nextCatScratchTime;
        private float nextSlimeSpikeTime;
        private readonly List<GameObject> activeSlimeSpikeEffects = new List<GameObject>();
        private float birdPeckStartedAt = -100f;
        private bool remoteWeaponAimEnabled;
        private Vector2 remoteWeaponAimDirection = Vector2.right;
        private Vector2 currentWeaponAimDirection = Vector2.right;
        private StageGun pendingRicochetGun;
        private int nextCarryEventSequence;

        public bool IsHolding => heldTransform != null;
        public bool IsAimingWeapon => heldTransform != null
            && (heldTransform.GetComponent<StageGun>() != null
                || heldTransform.GetComponent<StageBazooka>() != null
                || heldTransform.GetComponent<StageFlashlight>() != null);
        public Vector2 CurrentOnlineWeaponAimDirection => currentWeaponAimDirection.sqrMagnitude > 0.01f
            ? currentWeaponAimDirection.normalized
            : new Vector2(GetFacingDirection(), 0f);
        public string CurrentOnlineCarriedPlayerId => !string.IsNullOrEmpty(heldOnlinePlayerId)
            ? heldOnlinePlayerId
            : friendAttachedOnlinePlayerId;
        public string CurrentOnlineCarryAction => !string.IsNullOrEmpty(heldOnlinePlayerId)
            ? "pickup"
            : !string.IsNullOrEmpty(friendAttachedOnlinePlayerId) ? "friend_grab" : string.Empty;
        public Vector2 CurrentOnlineCarryOffset => !string.IsNullOrEmpty(friendAttachedOnlinePlayerId)
            ? (Vector2)slimeAttachLocalOffset
            : Vector2.zero;
        public int CurrentOnlineCarryEventSequence => nextCarryEventSequence;
        public string SlimeAttachedOnlinePlayerId => slimeAttachedPlayer != null && stageManager != null
            ? stageManager.GetOnlinePlayerId(slimeAttachedPlayer)
            : null;

        public bool IsHoldingTarget(Transform target)
        {
            return target != null
                && (heldTransform == target
                    || catClawedObject != null && catClawedObject.transform == target);
        }

        public void ApplyRemoteWeaponAim(bool aiming, Vector2 direction)
        {
            remoteWeaponAimEnabled = aiming;
            if (direction.sqrMagnitude > 0.01f)
            {
                remoteWeaponAimDirection = direction.normalized;
            }
        }

        public bool IsDraggingFriend(Transform target)
        {
            return slimeAttachedAsFriendCarrier && target != null && slimeAttachedPlayer != null
                && slimeAttachedPlayer.transform == target;
        }

        public bool IsCarryingFriend => slimeAttachedAsFriendCarrier && slimeAttachedPlayer != null;

        public void AuthorizeFriendCarrierUpwardSpeed(float upwardSpeed)
        {
            if (!IsCarryingFriend || float.IsNaN(upwardSpeed) || float.IsInfinity(upwardSpeed)) return;
            hasAuthorizedFriendCarrierBoost = true;
            authorizedFriendCarrierUpwardSpeed = Mathf.Max(
                MaxFriendCarrierUpwardSpeed,
                upwardSpeed);
        }

        public bool TryGetCurrentPlayerTopOffset(out float topOffset)
        {
            topOffset = 0f;
            if (playerBody == null || playerController == null
                || !TryGetSolidBounds(playerController, out Bounds ownBounds))
            {
                return false;
            }

            float top = ownBounds.max.y;
            if (IsCarryingFriend
                && TryGetSolidBounds(slimeAttachedPlayer, out Bounds carriedBounds))
            {
                top = Mathf.Max(top, carriedBounds.max.y);
            }

            topOffset = Mathf.Max(0f, top - playerBody.position.y);
            return true;
        }

        public bool ReleaseIfHolding(Transform target)
        {
            if (target != null && catClawedObject != null && catClawedObject.transform == target)
            {
                DetachCatFromObject(false);
                return true;
            }
            if (target == null || heldTransform != target)
            {
                return false;
            }

            DropHeld(Vector2.zero);
            return true;
        }

        public bool ReleaseIfDraggingFriend(Transform target)
        {
            if (!IsDraggingFriend(target))
            {
                return false;
            }

            DetachSlimeFromFriend(false);
            return true;
        }

        public bool TryPickupForScript(Transform target = null, StageObjectType? objectType = null)
        {
            if (heldTransform == null)
            {
                TryPickup(target, objectType);
            }
            return heldTransform != null;
        }

        public bool ThrowHeldForScript(Vector2 direction)
        {
            if (heldTransform == null)
            {
                return false;
            }
            if (heldTransform.GetComponent<StageGun>() != null || heldTransform.GetComponent<StageBazooka>() != null)
            {
                DropHeld(Vector2.zero);
                return true;
            }
            PrepareHeldThrowAnchor();
            Vector2 normalized = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.right;
            float multiplier = heldObject != null ? heldObject.ThrowMultiplier : 1f;
            float currentThrowSpeed = GetCurrentThrowSpeed();
            if (IsHeldGameplayKey())
            {
                currentThrowSpeed = Mathf.Clamp(currentThrowSpeed * 0.45f, 8f, 14f);
            }
            Vector2 throwVelocity = normalized * currentThrowSpeed * multiplier;
            GameSfx.PlayAt(SfxId.HumanThrow, transform.position);
            if (!string.IsNullOrEmpty(heldOnlinePlayerId))
            {
                // Scripted/recorded input must use the same network release path
                // as live F input. Without this, the target owner's transform
                // stream immediately overwrites the local throw velocity.
                SendCarryEvent("throw", throwVelocity);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.Log($"[PICO CARRY] Script throw target={heldOnlinePlayerId ?? "object"} " +
                $"speed={throwVelocity.magnitude:0.0} velocity=({throwVelocity.x:0.0},{throwVelocity.y:0.0}) " +
                $"armInk={(abilityController != null ? abilityController.CurrentProfile.ArmInk : 0f):0.0}");
#endif
            DropHeld(throwVelocity);
            return true;
        }

        public bool SetSlimeAttachmentForScript(bool attached, Transform target = null)
        {
            if (!CanAttachToFriend())
            {
                return false;
            }
            scriptedSlimeAttachment = true;
            scriptedSlimeAttachmentHeld = attached;
            scriptedFriendTarget = attached ? target : null;
            if (attached)
            {
                if (slimeAttachedPlayer == null && catClawedObject == null)
                {
                    TryAttachSlimeToFriend(target);
                    if (target == null && slimeAttachedPlayer == null) TryAttachCatToObject();
                }
            }
            else
            {
                DetachSlimeFromFriend(true);
                DetachCatFromObject(true);
            }
            return slimeAttachedPlayer != null || catClawedObject != null;
        }

        public Vector2 GetThrowDirectionForScript()
        {
            return GetThrowDirection();
        }

        public void ApplyActionForScript(
            bool actionHeld,
            bool actionPressed,
            Vector2 recordedThrowDirection,
            bool useRecordedThrowDirection)
        {
            scriptedActionEnabled = true;
            if (IsSlime())
            {
                if (actionPressed && Time.time >= nextSlimeSpikeTime)
                {
                    nextSlimeSpikeTime = Time.time + SlimeSpikeCooldown;
                    Vector2 direction = useRecordedThrowDirection
                        ? recordedThrowDirection
                        : GetSlimeSpikeDirection();
                    UseSlimeSpike(direction, true);
                }
                return;
            }
            if (CanAttachToFriend())
            {
                SetSlimeAttachmentForScript(actionHeld);
                return;
            }
            if (!IsHuman() || !actionPressed)
            {
                return;
            }
            if (heldTransform == null)
            {
                TryPickup();
            }
            else if (useRecordedThrowDirection)
            {
                ThrowHeldForScript(recordedThrowDirection);
            }
            else
            {
                ThrowHeld();
            }
        }

        private void Awake()
        {
            if (playerController == null)
            {
                playerController = GetComponent<PlayerController2D>();
            }

            if (abilityController == null)
            {
                abilityController = GetComponent<PlayerAbilityController>();
            }

            if (bodyBuilder == null)
            {
                bodyBuilder = GetComponent<BodyBuilder>();
            }

            if (playerBody == null)
            {
                playerBody = GetComponent<Rigidbody2D>();
            }

            if (onlineManager == null)
            {
                onlineManager = FindFirstObjectByType<OnlineManager>();
            }

            if (stageManager == null)
            {
                stageManager = FindFirstObjectByType<StageManager>();
            }

            carryableLayerMask |= 1 << gameObject.layer;
            pickupContactFilter = new ContactFilter2D();
            pickupContactFilter.SetLayerMask(carryableLayerMask);
            pickupContactFilter.useTriggers = false;
            CreateThrowPreview();
            CreateSlimeAttachmentVisual();
        }

        private void OnDisable()
        {
            if (!Application.isPlaying) return;
            ClearSlimeSpikeEffects();
            DetachSlimeFromFriend(false);
            DetachCatFromObject(false);
            DropHeld(Vector2.zero);
        }

        private bool LocalAbilityPressed()
        {
            return playerController != null
                ? playerController.ReadLocalAbilityPressed()
                : Input.GetKeyDown(KeyCode.F);
        }

        private bool LocalAbilityHeld()
        {
            return playerController != null
                ? playerController.ReadLocalAbilityHeld()
                : Input.GetKey(KeyCode.F);
        }

        private bool LocalPrimaryPressed()
        {
            return playerController != null
                ? playerController.ReadLocalPrimaryPressed()
                : Input.GetMouseButtonDown(0);
        }

#if NICO_DRAW_AI_TEST
        internal Vector2? ScriptedWeaponAim { get; set; }
#endif

        private Vector2 ResolveLocalAimPoint(Vector3 anchor)
        {
#if NICO_DRAW_AI_TEST
            if (ScriptedWeaponAim.HasValue) return ScriptedWeaponAim.Value;
#endif
            Vector2 gamepadAim = playerController != null
                ? playerController.ReadLocalAimDirection()
                : Vector2.zero;
            if (gamepadAim.sqrMagnitude >= 0.01f)
                return (Vector2)anchor + gamepadAim.normalized * 8f;
            LocalPlayerInputBinding binding = playerController != null ? playerController.InputBinding : null;
            if (binding != null && !binding.UsesLegacyKeyboardMouse)
                return (Vector2)anchor + Vector2.right * GetFacingDirection() * 8f;
            Camera camera = Camera.main;
            return camera != null
                ? (Vector2)camera.ScreenToWorldPoint(Input.mousePosition)
                : (Vector2)anchor + Vector2.right * GetFacingDirection() * 8f;
        }

        private void Update()
        {
            if (Time.timeScale <= 0f)
            {
                return;
            }

            if (IsRemoteOnlineReplica())
            {
                // A remote avatar exists for rendering and collisions only. It
                // must never consume this machine's F key, even for one frame
                // while a throw restores the carried body's physics state.
                return;
            }

            if (playerController != null && !playerController.ControlsEnabled)
            {
                ClearSlimeSpikeEffects();
                DetachSlimeFromFriend(false);
                DetachCatFromObject(false);
                return;
            }

            if (playerController != null && playerController.IsFriendCarried)
            {
                // Prevent reciprocal bird/cat grabs while being carried. The
                // turtle's shell and turn inputs remain handled by its movement
                // controller, so those abilities are still available.
                DetachSlimeFromFriend(false);
                DetachCatFromObject(false);
                HandleHeldWeaponInput();
                return;
            }

            if (scriptedActionEnabled)
            {
                return;
            }

            bool ricochetWeaponMode = stageManager != null && stageManager.CurrentStageId == "10-3";
            if (!ricochetWeaponMode && IsSlime())
            {
                DropHeld(Vector2.zero);
                DetachSlimeFromFriend(false);
                DetachCatFromObject(false);
                if (LocalAbilityPressed() && Time.time >= nextSlimeSpikeTime)
                {
                    nextSlimeSpikeTime = Time.time + SlimeSpikeCooldown;
                    UseSlimeSpike(GetSlimeSpikeDirection(), true);
                }
                return;
            }
            if (!ricochetWeaponMode && CanAttachToFriend())
            {
                DropHeld(Vector2.zero);
                if (IsBird() && !scriptedSlimeAttachment)
                {
                    // Bird carry uses the same press-to-toggle interaction as a
                    // human pickup: one F press grabs, the next releases. A
                    // forced collision drop still waits for the old press to be
                    // released before another grab can begin.
                    if (!LocalAbilityHeld()) friendGrabRequiresRelease = false;
                    if (LocalAbilityPressed() && !friendGrabRequiresRelease)
                    {
                        if (slimeAttachedPlayer != null || catClawedObject != null)
                        {
                            DetachSlimeFromFriend(true);
                            DetachCatFromObject(true);
                        }
                        else
                        {
                            TryAttachSlimeToFriend();
                            if (slimeAttachedPlayer == null) TryAttachCatToObject();
                        }
                    }
                    return;
                }
                bool attachHeld = scriptedSlimeAttachment
                    ? scriptedSlimeAttachmentHeld
                    : LocalAbilityHeld();
                if (!attachHeld)
                {
                    friendGrabRequiresRelease = false;
                }
                if (IsCat())
                {
                    if (attachHeld
                        && !friendGrabRequiresRelease
                        && slimeAttachedPlayer == null
                        && catClawedObject == null
                        && TryAttachSlimeToFriend(scriptedFriendTarget))
                    {
                        // An ally in grabbing range always wins over the scratch.
                        // F is therefore safe to use as a co-op carry action.
                        catScratchConsumesHold = false;
                        return;
                    }
                    if (LocalAbilityPressed()) UseCatScratch();
                    if (catScratchConsumesHold)
                    {
                        if (!LocalAbilityHeld()) catScratchConsumesHold = false;
                        return;
                    }
                }
                if (attachHeld)
                {
                    if (!friendGrabRequiresRelease
                        && slimeAttachedPlayer == null
                        && catClawedObject == null)
                    {
                        TryAttachSlimeToFriend(scriptedFriendTarget);
                        if (scriptedFriendTarget == null && slimeAttachedPlayer == null)
                        {
                            TryAttachCatToObject();
                        }
                    }
                }
                else
                {
                    DetachSlimeFromFriend(true);
                    DetachCatFromObject(true);
                }
                return;
            }

            DetachSlimeFromFriend(false);
            DetachCatFromObject(false);
            if (!IsHuman() && !ricochetWeaponMode)
            {
                DropHeld(Vector2.zero);
                return;
            }

            if (LocalAbilityPressed())
            {
                if (heldTransform == null)
                {
                    TryPickup();
                }
                else if (heldTransform.GetComponent<StageGun>() != null
                    || heldTransform.GetComponent<StageBazooka>() != null
                    || heldTransform.GetComponent<StageFlashlight>() != null)
                {
                    DropHeld(Vector2.zero);
                }
                else
                {
                    ThrowHeld();
                }
            }

            StageGun heldGun = heldTransform != null ? heldTransform.GetComponent<StageGun>() : null;
            StageBazooka heldBazooka = heldTransform != null ? heldTransform.GetComponent<StageBazooka>() : null;
            if (heldGun != null && LocalPrimaryPressed())
            {
                FireHeldGun(heldGun);
            }
            else if (heldBazooka != null && LocalPrimaryPressed())
            {
                heldBazooka.TryFire(ResolveLocalAimPoint(heldTransform.position));
            }
        }

        private void FixedUpdate()
        {
            bool draggingFriend = slimeAttachedPlayer != null && slimeAttachedAsFriendCarrier;
            if (draggingFriend
                && (friendCarryProxy == null
                    || (!string.IsNullOrEmpty(friendAttachedOnlinePlayerId)
                        && Time.unscaledTime >= nextFriendProxyRefreshAt)))
            {
                nextFriendProxyRefreshAt = Time.unscaledTime + 0.2f;
                RefreshFriendAttachmentCollisionIgnores();
            }

            if ((heldPlayerController == null && !draggingFriend) || playerBody == null)
            {
                return;
            }

            Vector2 velocity = playerBody.linearVelocity;
            if (float.IsNaN(velocity.x) || float.IsInfinity(velocity.x)
                || float.IsNaN(velocity.y) || float.IsInfinity(velocity.y))
            {
                playerBody.linearVelocity = Vector2.zero;
                return;
            }

            // A newly rebuilt carried-body collider used to be able to overlap
            // the carrier for one physics step and launch the carrier backwards.
            // Human movement, wind and speed rings remain below this generous
            // ceiling; only the tunnelling-producing impulse is discarded.
            if (!playerController.HasWeaponRecoilMomentum
                && Mathf.Abs(velocity.x) > MaxHeldPlayerCarrierHorizontalSpeed)
            {
                velocity.x = Mathf.Clamp(
                    velocity.x,
                    -MaxHeldPlayerCarrierHorizontalSpeed,
                    MaxHeldPlayerCarrierHorizontalSpeed);
                playerBody.linearVelocity = velocity;
            }

            // A dense carried drawing must never become a repeated upward
            // impulse source. Normal jumps and slime wall jumps stay below this
            // ceiling, while runaway carry feedback is cut immediately. A launch
            // from a jump pad or bazooka authorizes its speed so carrying a
            // friend does not reduce that launch to this safety ceiling.
            float allowedUpwardSpeed = MaxFriendCarrierUpwardSpeed;
            if (hasAuthorizedFriendCarrierBoost)
            {
                if (!draggingFriend || velocity.y <= MaxFriendCarrierUpwardSpeed)
                {
                    hasAuthorizedFriendCarrierBoost = false;
                    authorizedFriendCarrierUpwardSpeed = 0f;
                }
                else
                {
                    allowedUpwardSpeed = Mathf.Max(
                        allowedUpwardSpeed,
                        authorizedFriendCarrierUpwardSpeed);
                }
            }
            if (draggingFriend && velocity.y > allowedUpwardSpeed)
            {
                velocity.y = allowedUpwardSpeed;
                playerBody.linearVelocity = velocity;
            }

        }

        private void LateUpdate()
        {
            StageGun ricochetGunToFire = pendingRicochetGun;
            pendingRicochetGun = null;
            if (catClawedObject == null && (catClawedBody != null || catClawedColliders.Count > 0))
            {
                DetachCatFromObject(false);
            }
            if (HasSlimeAttachmentState())
            {
                FollowSlimeAttachedFriend();
            }
            else if (catClawedObject != null)
            {
                UpdateCatClawedObjectPose();
                if (IsBird()) UpdateBirdObjectAttachmentVisual();
                else UpdateCatObjectAttachmentVisual();
            }
            else if (remoteSlimeVisualTarget != null)
            {
                UpdateFriendAttachmentVisual(remoteSlimeVisualTarget, false);
            }
            else
            {
                SetSlimeAttachmentVisualVisible(false);
            }

            if (heldTransform == null)
            {
                if (heldBody != null
                    || heldPlayerController != null
                    || heldObject != null
                    || !string.IsNullOrEmpty(heldOnlinePlayerId)
                    || heldColliders.Count > 0)
                {
                    DropHeld(Vector2.zero);
                }
                SetThrowPreviewVisible(false);
                return;
            }

            if (heldPlayerCarryProxy == null
                || (!string.IsNullOrEmpty(heldOnlinePlayerId)
                    && Time.unscaledTime >= nextHeldProxyRefreshAt))
            {
                nextHeldProxyRefreshAt = Time.unscaledTime + 0.2f;
                RefreshHeldPlayerCollisionIgnores();
            }

            Vector3 anchor = GetHoldPosition();
            heldTransform.position = anchor;
            StageGun gun = heldTransform.GetComponent<StageGun>();
            StageBazooka bazooka = heldTransform.GetComponent<StageBazooka>();
            StageFlashlight flashlight = heldTransform.GetComponent<StageFlashlight>();
            if (gun != null)
            {
                Vector2 aim = ResolveHeldWeaponAim(anchor);
                gun.UpdateHeldPose(anchor, aim);
                if (gun == ricochetGunToFire) gun.TryFire(aim);
            }
            else if (bazooka != null)
            {
                Vector2 aim = ResolveHeldWeaponAim(anchor);
                bazooka.UpdateHeldPose(anchor, aim);
            }
            else if (flashlight != null)
            {
                Vector2 aim = ResolveHeldWeaponAim(anchor);
                flashlight.UpdateHeldPose(anchor, aim);
            }
            else
            {
                heldTransform.rotation = Quaternion.identity;
            }
            if (heldBody != null)
            {
                heldBody.linearVelocity = Vector2.zero;
                heldBody.angularVelocity = 0f;
            }

            bodyBuilder?.SetCarryPose(true, GetFacingDirection(), anchor);
            if (gun != null || bazooka != null || flashlight != null) SetThrowPreviewVisible(false);
            else UpdateThrowPreview(anchor);
        }

        private Vector2 ResolveHeldWeaponAim(Vector3 anchor)
        {
            Vector2 direction;
            if (IsRemoteOnlineReplica() && remoteWeaponAimEnabled)
            {
                direction = remoteWeaponAimDirection;
            }
            else
            {
                Vector2 aimWorld = ResolveLocalAimPoint(anchor);
                direction = aimWorld - (Vector2)anchor;
            }

            if (direction.sqrMagnitude < 0.01f) direction = new Vector2(GetFacingDirection(), 0f);
            currentWeaponAimDirection = direction.normalized;
            return (Vector2)anchor + currentWeaponAimDirection * 8f;
        }

        private void HandleHeldWeaponInput()
        {
            if (!IsHuman() || heldTransform == null) return;
            if (LocalAbilityPressed()
                && (heldTransform.GetComponent<StageGun>() != null
                    || heldTransform.GetComponent<StageBazooka>() != null
                    || heldTransform.GetComponent<StageFlashlight>() != null))
            {
                DropHeld(Vector2.zero);
                return;
            }
            if (!LocalPrimaryPressed()) return;
            Vector2 aim = ResolveLocalAimPoint(heldTransform.position);
            StageGun gun = heldTransform.GetComponent<StageGun>();
            if (gun != null) FireHeldGun(gun);
            else heldTransform.GetComponent<StageBazooka>()?.TryFire(aim);
        }

        private void FireHeldGun(StageGun gun)
        {
            // Take the shot after the held weapon has updated its anchor and aim.
            if (gun.UsesRicochetAim) pendingRicochetGun = gun;
            else gun.TryFire(ResolveLocalAimPoint(heldTransform.position));
        }

        public string GetWeaponRecoilTargetOnlineId()
        {
            PlayerCarryController recoilTarget = FindCarrierOfThisPlayer() ?? this;
            if (stageManager == null) stageManager = FindFirstObjectByType<StageManager>();
            string onlineCarrierId = stageManager != null
                ? stageManager.GetOnlineCarrierPlayerId(playerController)
                : null;
            if (!string.IsNullOrEmpty(onlineCarrierId)) return onlineCarrierId;
            return stageManager != null ? stageManager.GetOnlinePlayerId(recoilTarget.playerController) : null;
        }

        public bool IsCarriedForWeaponRecoil()
        {
            if (FindCarrierOfThisPlayer() != null) return true;
            if (stageManager == null) stageManager = FindFirstObjectByType<StageManager>();
            return stageManager != null
                && !string.IsNullOrEmpty(stageManager.GetOnlineCarrierPlayerId(playerController));
        }

        public void ApplyDirectWeaponRecoil(Vector2 velocityChange, bool allowCarryBoost = false)
        {
            PlayerCarryController recoilTarget = FindCarrierOfThisPlayer() ?? this;
            Rigidbody2D targetBody = recoilTarget.playerBody;
            if (targetBody == null || targetBody.bodyType != RigidbodyType2D.Dynamic) return;
            PlayerController2D targetController = recoilTarget.playerController;
            if (targetController != null)
            {
                targetController.ApplyWeaponRecoil(velocityChange);
                if (allowCarryBoost && velocityChange.y > 0f)
                    recoilTarget.AuthorizeFriendCarrierUpwardSpeed(targetBody.linearVelocity.y);
                return;
            }
            float speedLimit = Mathf.Max(28f, velocityChange.magnitude);
            targetBody.linearVelocity = Vector2.ClampMagnitude(
                targetBody.linearVelocity + velocityChange, speedLimit);
        }

        public void RollbackDirectWeaponRecoil(Vector2 appliedVelocityChange)
        {
            PlayerCarryController recoilTarget = FindCarrierOfThisPlayer() ?? this;
            Rigidbody2D targetBody = recoilTarget.playerBody;
            if (targetBody == null || targetBody.bodyType != RigidbodyType2D.Dynamic) return;
            PlayerController2D targetController = recoilTarget.playerController;
            if (targetController != null)
            {
                targetController.RollbackWeaponRecoil(appliedVelocityChange);
                return;
            }
            targetBody.linearVelocity -= appliedVelocityChange;
        }

        private PlayerCarryController FindCarrierOfThisPlayer()
        {
            PlayerCarryController[] carriers = FindObjectsByType<PlayerCarryController>(FindObjectsSortMode.None);
            for (int i = 0; i < carriers.Length; i++)
                if (carriers[i] != null && carriers[i] != this && carriers[i].IsDraggingFriend(transform))
                    return carriers[i];
            return null;
        }

        private bool TryAttachSlimeToFriend(Transform target = null)
        {
            PlayerController2D[] players = FindObjectsByType<PlayerController2D>(FindObjectsSortMode.None);
            Collider2D[] ownColliders = GetComponentsInChildren<Collider2D>(false);
            PlayerController2D bestPlayer = null;
            Rigidbody2D bestBody = null;
            float bestDistance = float.PositiveInfinity;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerController2D candidate = players[i];
                if (candidate == null || candidate == playerController || !candidate.gameObject.activeInHierarchy)
                {
                    continue;
                }
                if (target != null && candidate.transform != target) continue;

                PlayerCarryController candidateCarry = candidate.GetComponent<PlayerCarryController>();
                if (candidateCarry != null
                    && (candidateCarry.IsHoldingTarget(transform)
                        || candidateCarry.IsDraggingFriend(transform)))
                {
                    continue;
                }

                Rigidbody2D candidateBody = candidate.GetComponent<Rigidbody2D>();
                if (candidateBody == null || !candidateBody.simulated)
                {
                    continue;
                }

                Collider2D[] candidateColliders = candidate.GetComponentsInChildren<Collider2D>(false);
                float distance = GetClosestColliderDistance(ownColliders, candidateColliders);
                float attachReach = IsFriendCarrier() ? Mathf.Max(0.75f, slimeFriendAttachReach) : slimeFriendAttachReach;
                if (distance <= attachReach
                    && distance < bestDistance
                    && !HasSolidRoomBarrier(transform.position, candidate.transform.position, transform, candidate.transform))
                {
                    bestDistance = distance;
                    bestPlayer = candidate;
                    bestBody = candidateBody;
                }
            }

            if (bestPlayer == null || bestBody == null || playerBody == null)
            {
                return false;
            }

            slimeAttachedPlayer = bestPlayer;
            slimeAttachedBody = bestBody;
            slimeAttachedAsFriendCarrier = IsFriendCarrier();
            remoteSlimeVisualTarget = null;
            slimeAttachLocalOffset = slimeAttachedAsFriendCarrier
                ? transform.InverseTransformVector(bestPlayer.transform.position - transform.position)
                : bestPlayer.transform.InverseTransformVector(transform.position - bestPlayer.transform.position);
            if (IsBird())
            {
                slimeAttachLocalOffset = CalculateBirdCarryOffset(bestPlayer);
            }
            else if (IsCat())
            {
                slimeAttachLocalOffset = CalculateCatCarryOffset(bestPlayer);
            }
            if (slimeAttachLocalOffset.sqrMagnitude < 0.12f)
            {
                slimeAttachLocalOffset = slimeAttachedAsFriendCarrier
                    ? new Vector3(GetFacingDirection() * 0.78f, 0.18f, 0f)
                    : Vector3.right * -bestPlayer.FacingDirection * 0.55f;
            }

            Rigidbody2D bodyToSuspend = slimeAttachedAsFriendCarrier ? slimeAttachedBody : playerBody;
            slimePreviousBodyType = bodyToSuspend.bodyType;
            slimePreviousSimulated = bodyToSuspend.simulated;
            slimePreviousGravityScale = bodyToSuspend.gravityScale;
            slimePreviousFreezeRotation = bodyToSuspend.freezeRotation;
            bodyToSuspend.bodyType = RigidbodyType2D.Kinematic;
            bodyToSuspend.gravityScale = 0f;
            bodyToSuspend.freezeRotation = true;
            bodyToSuspend.linearVelocity = Vector2.zero;
            bodyToSuspend.angularVelocity = 0f;
            if (slimeAttachedAsFriendCarrier)
            {
                // Suspend a dense drawing as one body. This avoids maintaining
                // thousands of child collider proxies while it follows us.
                bodyToSuspend.simulated = false;
            }
            slimeAttachedTargetPreviousControlsEnabled = bestPlayer.ControlsEnabled;
            if (slimeAttachedAsFriendCarrier)
            {
                bestPlayer.SetFriendCarried(true);
                bestPlayer.SetHumanCarryStruggling(false);
                friendAttachedOnlinePlayerId = GetHeldOnlinePlayerId(bestPlayer);
                SendFriendAttachEvent("friend_grab", friendAttachedOnlinePlayerId, Vector2.zero);
            }

            slimeOwnColliders = GetComponentsInChildren<Collider2D>(false);
            if (TryGetColliderBounds(slimeOwnColliders, out Bounds carrierBounds))
            {
                Vector3 scale = transform.lossyScale;
                friendCarrierBoundsLocalCenter = transform.InverseTransformPoint(carrierBounds.center);
                friendCarrierBoundsLocalSize = new Vector3(
                    carrierBounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
                    carrierBounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
                    carrierBounds.size.z);
                hasFriendCarrierBoundsCache = true;
            }
            else
            {
                hasFriendCarrierBoundsCache = false;
            }
            Collider2D[] targetColliders = bestPlayer.GetComponentsInChildren<Collider2D>(false);
            friendCarryProxy = CreateCarryProxy(
                bestPlayer,
                targetColliders,
                friendCarryOriginalColliders,
                friendCarryOriginalEnabledStates,
                friendCarryOriginalTriggerStates,
                slimeOwnColliders.Length > CarryProxyColliderThreshold,
                false);
            friendCarryOriginalColliderSet.Clear();
            for (int i = 0; i < friendCarryOriginalColliders.Count; i++)
            {
                friendCarryOriginalColliderSet.Add(friendCarryOriginalColliders[i]);
            }
            slimeTargetColliders = friendCarryProxy != null
                ? new[] { friendCarryProxy }
                : targetColliders;
            if (friendCarryProxy == null)
            {
                SetCollisionIgnored(slimeOwnColliders, slimeTargetColliders, true);
            }
            FollowSlimeAttachedFriend();
            if (slimeAttachedPlayer == null)
            {
                return false;
            }
            if (IsCat()) PlayCatGrabBurst(bestPlayer);
            else if (IsBird()) PlayBirdPeckBurst(bestPlayer);
            GameSfx.PlayAt(GetFriendAttachSfx(), transform.position, 1.1f);
            return true;
        }

        private Vector3 CalculateBirdCarryOffset(PlayerController2D target)
        {
            Collider2D[] own = GetComponentsInChildren<Collider2D>(false);
            Collider2D[] carried = target != null
                ? target.GetComponentsInChildren<Collider2D>(false)
                : null;
            if (!TryGetColliderBounds(own, out Bounds ownBounds)
                || !TryGetColliderBounds(carried, out Bounds carriedBounds))
            {
                return new Vector3(GetFacingDirection() * 0.38f, 1.12f, 0f);
            }

            // Place the carried drawing by its actual collider bounds, rather
            // than by its root. This keeps even unusually tall custom drawings
            // completely above the bird.
            const float verticalGap = 0.12f;
            float desiredCenterX = ownBounds.center.x + GetFacingDirection() * 0.2f;
            Vector3 desiredRoot = target.transform.position + new Vector3(
                desiredCenterX - carriedBounds.center.x,
                ownBounds.max.y + verticalGap - carriedBounds.min.y,
                0f);
            return transform.InverseTransformVector(desiredRoot - transform.position);
        }

        private Vector3 CalculateCatCarryOffset(PlayerController2D target)
        {
            Collider2D[] own = GetComponentsInChildren<Collider2D>(false);
            Collider2D[] carried = target != null
                ? target.GetComponentsInChildren<Collider2D>(false)
                : null;
            if (target == null
                || !TryGetColliderBounds(own, out Bounds ownBounds)
                || !TryGetColliderBounds(carried, out Bounds carriedBounds))
            {
                return new Vector3(GetFacingDirection() * 0.78f, 0.34f, 0f);
            }

            // Two cats normally meet with both sets of feet on the floor. If
            // that exact height is preserved, the carried cat's long hand-drawn
            // feet repeatedly sweep the ground and make horizontal motion judder.
            // Keep the natural side grip, but lift the carried feet clear.
            const float footClearance = 0.34f;
            float desiredRootX = target.transform.position.x;
            float horizontalOffset = desiredRootX - transform.position.x;
            if (Mathf.Abs(horizontalOffset) < 0.48f)
            {
                desiredRootX = transform.position.x + GetFacingDirection() * 0.72f;
            }
            float desiredRootY = target.transform.position.y
                + ownBounds.min.y + footClearance - carriedBounds.min.y;
            Vector3 desiredRoot = new Vector3(desiredRootX, desiredRootY, target.transform.position.z);
            return transform.InverseTransformVector(desiredRoot - transform.position);
        }

        private void TryAttachCatToObject()
        {
            if (!CanAttachToFriend() || playerBody == null)
            {
                return;
            }

            Bounds playerBounds;
            if (!TryGetPlayerBounds(out playerBounds))
            {
                playerBounds = new Bounds(transform.position, Vector3.one * pickupRadius);
            }

            Vector2 searchSize = new Vector2(
                Mathf.Max(pickupRadius, playerBounds.size.x + pickupReach * 2f),
                Mathf.Max(pickupRadius, playerBounds.size.y + pickupReach * 2f));
            pickupHits.Clear();
            Physics2D.OverlapBox(playerBounds.center, searchSize, 0f, pickupContactFilter, pickupHits);
            Collider2D[] ownColliders = GetComponentsInChildren<Collider2D>(false);
            CarryableObject bestObject = null;
            Rigidbody2D bestBody = null;
            Collider2D bestCollider = null;
            float bestDistance = float.PositiveInfinity;

            for (int i = 0; i < pickupHits.Count; i++)
            {
                Collider2D hit = pickupHits[i];
                if (hit == null || hit.transform.IsChildOf(transform))
                {
                    continue;
                }

                CarryableObject candidate = hit.GetComponentInParent<CarryableObject>();
                Rigidbody2D candidateBody = candidate != null ? candidate.GetComponent<Rigidbody2D>() : null;
                if (candidate == null || candidateBody == null || !candidateBody.simulated
                    || candidateBody.bodyType == RigidbodyType2D.Static
                    || IsCarryableControlledByAnotherPlayer(candidate.transform))
                {
                    continue;
                }

                float distance = GetClosestColliderDistance(ownColliders, hit);
                if (distance <= Mathf.Max(0.75f, slimeFriendAttachReach) && distance < bestDistance)
                {
                    bestDistance = distance;
                    bestObject = candidate;
                    bestBody = candidateBody;
                    bestCollider = hit;
                }
            }

            if (bestObject == null || bestBody == null || bestCollider == null)
            {
                return;
            }

            catClawedObject = bestObject;
            catClawedBody = bestBody;
            Vector2 contact = bestCollider.ClosestPoint(playerBounds.center);
            catClawedPreviousBodyType = catClawedBody.bodyType;
            catClawedPreviousGravityScale = catClawedBody.gravityScale;
            catClawedPreviousFreezeRotation = catClawedBody.freezeRotation;

            Bounds objectBounds = GetSolidBounds(catClawedObject.gameObject);
            float facing = GetFacingDirection();
            Vector3 desiredCenter = new Vector3(
                playerBounds.center.x + facing * (playerBounds.extents.x + objectBounds.extents.x + 0.16f),
                playerBounds.center.y,
                catClawedObject.transform.position.z);
            Vector3 desiredRoot = catClawedObject.transform.position + desiredCenter - objectBounds.center;
            desiredRoot.z = catClawedObject.transform.position.z;
            catClawedLocalOffset = transform.InverseTransformPoint(desiredRoot);
            catClawedLocalRotation = Quaternion.Inverse(transform.rotation) * catClawedObject.transform.rotation;

            catClawedColliders.Clear();
            catClawedColliderEnabledStates.Clear();
            catClawedColliderTriggerStates.Clear();
            catClawedObject.GetComponentsInChildren(true, catClawedColliders);
            for (int i = 0; i < catClawedColliders.Count; i++)
            {
                Collider2D collider = catClawedColliders[i];
                catClawedColliderEnabledStates.Add(collider != null && collider.enabled);
                catClawedColliderTriggerStates.Add(collider != null && collider.isTrigger);
                if (collider != null) collider.enabled = false;
            }

            catClawedBody.bodyType = RigidbodyType2D.Kinematic;
            catClawedBody.gravityScale = 0f;
            catClawedBody.freezeRotation = true;
            catClawedBody.linearVelocity = Vector2.zero;
            catClawedBody.angularVelocity = 0f;
            UpdateCatClawedObjectPose();
            ResolveGimmickSyncManager()?.BeginLocalObjectCarry(catClawedObject.transform);
            if (IsBird())
            {
                UpdateBirdObjectAttachmentVisual();
                PlayBirdPeckBurst(catClawedObject.gameObject);
            }
            else UpdateCatObjectAttachmentVisual();
            GameSfx.PlayAt(GetFriendAttachSfx(), contact, 1.1f);
        }

        private bool IsCarryableControlledByAnotherPlayer(Transform candidate)
        {
            PlayerCarryController[] carriers = FindObjectsByType<PlayerCarryController>(FindObjectsSortMode.None);
            for (int i = 0; i < carriers.Length; i++)
            {
                PlayerCarryController carrier = carriers[i];
                if (carrier != null && carrier != this && carrier.IsHoldingTarget(candidate))
                {
                    return true;
                }
            }
            return false;
        }

        private void DetachCatFromObject(bool playSound)
        {
            if (catClawedObject == null && catClawedBody == null && catClawedColliders.Count == 0)
            {
                return;
            }

            Transform releasedTransform = catClawedObject != null ? catClawedObject.transform : null;
            Vector2 releaseVelocity = playerBody != null ? playerBody.linearVelocity : Vector2.zero;
            if (releasedTransform != null)
            {
                ResolveGimmickSyncManager()?.EndLocalObjectCarry(releasedTransform, releaseVelocity);
            }
            Collider2D[] releasedColliders = catClawedColliders.ToArray();
            Collider2D[] carrierColliders = GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < catClawedColliders.Count; i++)
            {
                Collider2D collider = catClawedColliders[i];
                if (collider == null) continue;
                collider.isTrigger = i < catClawedColliderTriggerStates.Count && catClawedColliderTriggerStates[i];
                collider.enabled = i < catClawedColliderEnabledStates.Count
                    ? catClawedColliderEnabledStates[i]
                    : true;
            }
            if (catClawedBody != null)
            {
                catClawedBody.bodyType = catClawedPreviousBodyType;
                catClawedBody.gravityScale = catClawedPreviousGravityScale;
                catClawedBody.freezeRotation = catClawedPreviousFreezeRotation;
                catClawedBody.linearVelocity = releaseVelocity;
                catClawedBody.angularVelocity = 0f;
            }
            SetCollisionIgnored(releasedColliders, carrierColliders, true);
            RestoreReleasedCollisionsSafely(releasedColliders, carrierColliders);
            catClawedObject = null;
            catClawedBody = null;
            catClawedColliders.Clear();
            catClawedColliderEnabledStates.Clear();
            catClawedColliderTriggerStates.Clear();
            SetSlimeAttachmentVisualVisible(false);
            if (playSound)
            {
                GameSfx.PlayAt(GetFriendReleaseSfx(), transform.position, 0.9f);
            }
        }

        private void UpdateCatClawedObjectPose()
        {
            if (catClawedObject == null || catClawedBody == null) return;
            Vector3 localOffset = catClawedLocalOffset;
            localOffset.x = Mathf.Abs(localOffset.x) * GetFacingDirection();
            Vector3 target = transform.TransformPoint(localOffset);
            catClawedObject.transform.position = target;
            catClawedObject.transform.rotation = transform.rotation * catClawedLocalRotation;
            catClawedBody.position = target;
            catClawedBody.linearVelocity = Vector2.zero;
            catClawedBody.angularVelocity = 0f;
        }

        private void FollowSlimeAttachedFriend()
        {
            if (slimeAttachedPlayer == null
                || !slimeAttachedPlayer.gameObject.activeInHierarchy
                || slimeAttachedBody == null)
            {
                DetachSlimeFromFriend(false);
                return;
            }

            if (slimeAttachedAsFriendCarrier)
            {
                Vector3 desiredAnchor = transform.position + transform.TransformVector(slimeAttachLocalOffset);
                Vector3 targetAnchor = desiredAnchor;
                targetAnchor = ConstrainCarriedFriendToSolidGeometry(targetAnchor);
                targetAnchor = ConstrainCarriedFriendToStageBoundary(targetAnchor);
                slimeAttachedPlayer.transform.position = targetAnchor;
                slimeAttachedBody.position = targetAnchor;
                slimeAttachedBody.linearVelocity = playerBody != null ? playerBody.linearVelocity : Vector2.zero;
                slimeAttachedBody.angularVelocity = 0f;

                // A bird carries its ally above its head. In a narrow passage the
                // desired pair pose may not fit between the floor and ceiling.
                // Never teleport the carrier through the opposite wall to preserve
                // that pose; release the grip if the safe target position separates
                // too far from the requested attachment point.
                if (((Vector2)(targetAnchor - desiredAnchor)).sqrMagnitude > 0.2025f)
                {
                    // F is a hold input. Without this latch, a wall-forced
                    // release reconnects on the very next frame and repeats
                    // forever until the key is released.
                    friendGrabRequiresRelease = true;
                    DetachSlimeFromFriend(true);
                    return;
                }
            }
            else
            {
                Vector3 anchor = slimeAttachedPlayer.transform.position
                    + slimeAttachedPlayer.transform.TransformVector(slimeAttachLocalOffset);
                transform.position = anchor;
                transform.rotation = Quaternion.identity;
                if (playerBody != null)
                {
                    playerBody.position = anchor;
                    playerBody.rotation = 0f;
                    playerBody.linearVelocity = slimeAttachedBody.linearVelocity;
                    playerBody.angularVelocity = 0f;
                }
            }

            UpdateFriendAttachmentVisual(slimeAttachedPlayer, true);
        }

        private Vector3 ConstrainCarriedFriendToSolidGeometry(Vector3 targetAnchor)
        {
            if (slimeAttachedPlayer == null) return targetAnchor;

            Vector2 currentPosition = slimeAttachedPlayer.transform.position;
            Vector2 movement = (Vector2)targetAnchor - currentPosition;
            float distance = movement.magnitude;
            if (distance <= 0.0001f) return targetAnchor;

            Vector2 direction = movement / distance;
            float allowedDistance = distance;
            ContactFilter2D filter = new ContactFilter2D
            {
                useTriggers = false,
                useLayerMask = true,
                layerMask = 1 << 6
            };

            // Sweep one aggregate shape against terrain only. Character line
            // colliders never enter this query, regardless of drawing density.
            if (TryGetSolidBounds(slimeAttachedPlayer, out Bounds carriedBounds))
            {
                carriedFriendCastHits.Clear();
                Physics2D.BoxCast(
                    carriedBounds.center,
                    new Vector2(
                        Mathf.Max(0.05f, carriedBounds.size.x),
                        Mathf.Max(0.05f, carriedBounds.size.y)),
                    0f,
                    direction,
                    filter,
                    carriedFriendCastHits,
                    distance);
                for (int hitIndex = 0; hitIndex < carriedFriendCastHits.Count; hitIndex++)
                {
                    RaycastHit2D hit = carriedFriendCastHits[hitIndex];
                    Collider2D hitCollider = hit.collider;
                    if (hitCollider == null || hitCollider.isTrigger) continue;
                    if (hitCollider.transform.IsChildOf(slimeAttachedPlayer.transform)) continue;
                    if (hitCollider.GetComponentInParent<PlayerController2D>() != null) continue;
                    if (Vector2.Dot(direction, hit.normal) >= -0.01f) continue;

                    allowedDistance = Mathf.Min(
                        allowedDistance,
                        Mathf.Max(0f, hit.distance - 0.06f));
                }
            }

            if (allowedDistance >= distance - 0.0001f) return targetAnchor;

            Vector3 constrainedAnchor = currentPosition + direction * allowedDistance;
            constrainedAnchor.z = targetAnchor.z;
            Vector3 correction = constrainedAnchor - targetAnchor;
            if (playerBody != null)
            {
                Vector2 velocity = playerBody.linearVelocity;
                if (Mathf.Abs(correction.x) > 0.001f) velocity.x = 0f;
                if (Mathf.Abs(correction.y) > 0.001f) velocity.y = 0f;
                playerBody.linearVelocity = velocity;
            }
            return constrainedAnchor;
        }

        private Vector3 ConstrainCarriedFriendToStageBoundary(Vector3 targetAnchor)
        {
            if (!TryGetSolidBounds(slimeAttachedPlayer, out Bounds carriedBounds))
            {
                return targetAnchor;
            }

            StageEditorObject[] stageObjects = Object.FindObjectsByType<StageEditorObject>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < stageObjects.Length; i++)
            {
                StageEditorObject boundary = stageObjects[i];
                if (boundary == null || boundary.type != StageObjectType.StageBoundary) continue;

                const float margin = 0.10f;
                if (!StageObjectFactory.TryGetStageBoundaryInnerEdges(
                        boundary, out float left, out float right, out float top))
                {
                    continue;
                }
                left += margin;
                right -= margin;
                top -= margin;
                Vector3 boundsCenterOffset = carriedBounds.center - slimeAttachedPlayer.transform.position;
                Vector3 proposedCenter = targetAnchor + boundsCenterOffset;
                Vector3 correction = Vector3.zero;

                if (proposedCenter.x - carriedBounds.extents.x < left)
                    correction.x = left - (proposedCenter.x - carriedBounds.extents.x);
                else if (proposedCenter.x + carriedBounds.extents.x > right)
                    correction.x = right - (proposedCenter.x + carriedBounds.extents.x);
                if (proposedCenter.y + carriedBounds.extents.y > top)
                    correction.y = top - (proposedCenter.y + carriedBounds.extents.y);

                if (correction.sqrMagnitude > 0.000001f)
                {
                    targetAnchor += correction;
                    if (playerBody != null)
                    {
                        Vector2 velocity = playerBody.linearVelocity;
                        if (correction.y < 0f && velocity.y > 0f) velocity.y = 0f;
                        if (Mathf.Abs(correction.x) > 0.001f) velocity.x = 0f;
                        playerBody.linearVelocity = velocity;
                    }
                }
                break;
            }

            return targetAnchor;
        }

        private void DetachSlimeFromFriend(bool playSound)
        {
            if (!HasSlimeAttachmentState())
            {
                return;
            }

            PlayerController2D releasedTarget = slimeAttachedPlayer;
            bool friendDragging = slimeAttachedAsFriendCarrier;
            Vector2 releaseVelocity = friendDragging && playerBody != null
                ? playerBody.linearVelocity
                : slimeAttachedBody != null ? slimeAttachedBody.linearVelocity : Vector2.zero;
            Collider2D[] releasedOwnColliders = slimeOwnColliders;
            Collider2D[] releasedTargetColliders = slimeTargetColliders;
            Collider2D releasedProxy = friendCarryProxy;
            Collider2D[] releasedOriginalColliders = friendCarryOriginalColliders.ToArray();
            bool[] releasedOriginalEnabledStates = friendCarryOriginalEnabledStates.ToArray();
            bool[] releasedOriginalTriggerStates = friendCarryOriginalTriggerStates.ToArray();
            bool separatedFromTarget = releasedTarget != null && !friendDragging && SeparateFromAttachmentTarget(
                releasedTarget, releasedOwnColliders, releasedTargetColliders);
            if (friendDragging)
            {
                SendFriendAttachEvent("friend_release", friendAttachedOnlinePlayerId, releaseVelocity);
            }
            slimeAttachedPlayer = null;
            slimeAttachedBody = null;
            slimeAttachedAsFriendCarrier = false;
            hasAuthorizedFriendCarrierBoost = false;
            authorizedFriendCarrierUpwardSpeed = 0f;
            friendAttachedOnlinePlayerId = null;
            slimeOwnColliders = new Collider2D[0];
            slimeTargetColliders = new Collider2D[0];
            friendCarryProxy = null;
            friendCarryOriginalColliders.Clear();
            friendCarryOriginalColliderSet.Clear();
            friendCarryOriginalEnabledStates.Clear();
            friendCarryOriginalTriggerStates.Clear();
            hasFriendCarrierBoundsCache = false;
            SetSlimeAttachmentVisualVisible(false);

            Rigidbody2D bodyToRestore = friendDragging && releasedTarget != null
                ? releasedTarget.GetComponent<Rigidbody2D>()
                : !friendDragging ? playerBody : null;
            if (bodyToRestore != null)
            {
                bodyToRestore.bodyType = slimePreviousBodyType;
                bodyToRestore.simulated = slimePreviousSimulated;
                bodyToRestore.gravityScale = slimePreviousGravityScale;
                bodyToRestore.freezeRotation = slimePreviousFreezeRotation;
                bodyToRestore.rotation = 0f;
                bodyToRestore.linearVelocity = releaseVelocity;
                bodyToRestore.angularVelocity = 0f;
            }
            if (friendDragging && releasedTarget != null)
            {
                releasedTarget.SetFriendCarried(false);
                releasedTarget.SetControlsEnabled(slimeAttachedTargetPreviousControlsEnabled);
            }

            if (releasedProxy != null)
            {
                RestoreCarryProxySafely(
                    releasedProxy,
                    releasedOriginalColliders,
                    releasedOriginalEnabledStates,
                    releasedOriginalTriggerStates,
                    releasedOwnColliders);
            }
            else if (releasedOwnColliders.Length > 0 && releasedTargetColliders.Length > 0)
            {
                if (separatedFromTarget)
                {
                    SetCollisionIgnored(releasedOwnColliders, releasedTargetColliders, false);
                }
                else
                {
                    RestoreReleasedCollisionsSafely(releasedOwnColliders, releasedTargetColliders);
                }
            }
            if (playSound)
            {
                GameSfx.PlayAt(GetFriendReleaseSfx(), transform.position, 0.9f);
            }
        }

        private bool HasSlimeAttachmentState()
        {
            return slimeAttachedPlayer != null
                || slimeAttachedBody != null
                || slimeOwnColliders.Length > 0
                || slimeTargetColliders.Length > 0
                || friendCarryProxy != null
                || friendCarryOriginalColliders.Count > 0;
        }

        private bool SeparateFromAttachmentTarget(
            PlayerController2D target,
            Collider2D[] ownColliders,
            Collider2D[] targetColliders)
        {
            if (target == null || playerBody == null
                || !TryGetColliderBounds(ownColliders, out Bounds ownBounds)
                || !TryGetColliderBounds(targetColliders, out Bounds targetBounds))
            {
                return false;
            }
            if (!ownBounds.Intersects(targetBounds))
            {
                return true;
            }

            Vector2 relative = ownBounds.center - targetBounds.center;
            if (relative.sqrMagnitude < 0.0001f)
            {
                relative = target.transform.TransformVector(slimeAttachLocalOffset);
            }
            if (relative.sqrMagnitude < 0.0001f)
            {
                relative = Vector2.up;
            }

            float horizontalScore = Mathf.Abs(relative.x)
                / Mathf.Max(0.01f, ownBounds.extents.x + targetBounds.extents.x);
            float verticalScore = Mathf.Abs(relative.y)
                / Mathf.Max(0.01f, ownBounds.extents.y + targetBounds.extents.y);
            const float separationGap = 0.065f;
            Vector3 correction = Vector3.zero;
            if (verticalScore >= horizontalScore)
            {
                correction.y = relative.y >= 0f
                    ? targetBounds.max.y + separationGap - ownBounds.min.y
                    : targetBounds.min.y - separationGap - ownBounds.max.y;
            }
            else
            {
                correction.x = relative.x >= 0f
                    ? targetBounds.max.x + separationGap - ownBounds.min.x
                    : targetBounds.min.x - separationGap - ownBounds.max.x;
            }

            transform.position += correction;
            playerBody.position = transform.position;
            Physics2D.SyncTransforms();
            return true;
        }

        private static bool TryGetColliderBounds(Collider2D[] colliders, out Bounds bounds)
        {
            bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool found = false;
            if (colliders == null)
            {
                return false;
            }
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || !collider.enabled || collider.isTrigger)
                {
                    continue;
                }
                if (!found)
                {
                    bounds = collider.bounds;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }
            return found;
        }

        public void ApplyRemoteSlimeAttachment(PlayerController2D target)
        {
            if (remoteSlimeVisualTarget == target)
            {
                return;
            }

            bool wasAttached = remoteSlimeVisualTarget != null;
            remoteSlimeVisualTarget = target;
            if (target != null)
            {
                if (IsCat()) PlayCatGrabBurst(target);
                else if (IsBird()) PlayBirdPeckBurst(target);
                GameSfx.PlayAt(GetFriendAttachSfx(), transform.position, 0.9f);
            }
            else if (wasAttached)
            {
                GameSfx.PlayAt(GetFriendReleaseSfx(), transform.position, 0.8f);
                SetSlimeAttachmentVisualVisible(false);
            }
        }

        private void TryPickup(Transform target = null, StageObjectType? objectType = null)
        {
            Bounds playerBounds;
            if (!TryGetPlayerBounds(out playerBounds))
            {
                playerBounds = new Bounds(transform.position, new Vector3(pickupRadius, pickupRadius, 0f));
            }

            Vector2 searchCenter = playerBounds.center;
            Vector2 searchSize = new Vector2(
                Mathf.Max(pickupRadius, playerBounds.size.x + pickupReach * 2f),
                Mathf.Max(pickupRadius, playerBounds.size.y + pickupReach * 2f));
            pickupHits.Clear();
            Physics2D.OverlapBox(searchCenter, searchSize, 0f, pickupContactFilter, pickupHits);
            Collider2D[] playerColliders = GetComponentsInChildren<Collider2D>(false);
            Transform bestTransform = null;
            CarryableObject bestCarryable = null;
            PlayerController2D bestPlayer = null;
            Rigidbody2D bestBody = null;
            float bestDistance = float.PositiveInfinity;
            float bestCenterDistance = float.PositiveInfinity;

            for (int i = 0; i < pickupHits.Count; i++)
            {
                Collider2D hit = pickupHits[i];
                if (hit == null || hit.transform.IsChildOf(transform))
                {
                    continue;
                }

                CarryableObject candidate = hit.GetComponentInParent<CarryableObject>();
                PlayerController2D candidatePlayer = hit.GetComponentInParent<PlayerController2D>();
                Transform candidateTransform = candidate != null ? candidate.transform : candidatePlayer != null ? candidatePlayer.transform : null;
                if (candidateTransform == null)
                {
                    continue;
                }
                if (target != null && candidateTransform != target) continue;
                if (objectType.HasValue && (candidate == null
                    || !candidateTransform.TryGetComponent(out StageEditorObject marker)
                    || marker.type != objectType.Value)) continue;

                PlayerCarryController candidateCarry = candidatePlayer != null
                    ? candidatePlayer.GetComponent<PlayerCarryController>()
                    : null;
                if (candidateCarry != null
                    && (candidateCarry.IsHoldingTarget(transform)
                        || candidateCarry.IsDraggingFriend(transform)))
                {
                    // Never create A -> B -> A. Both LateUpdate followers would
                    // otherwise keep adding their carry offsets forever.
                    continue;
                }

                Rigidbody2D candidateBody = candidateTransform.GetComponent<Rigidbody2D>();
                if (candidateBody == null || candidateBody.bodyType == RigidbodyType2D.Static)
                {
                    continue;
                }

                if (candidatePlayer != null
                    && HasSolidRoomBarrier(playerBounds.center, hit.bounds.center, transform, candidatePlayer.transform))
                {
                    continue;
                }

                float distance = playerColliders.Length > 96
                    ? GetBoundsDistance(playerBounds, hit.bounds)
                    : GetClosestColliderDistance(playerColliders, hit);
                if (distance > pickupReach)
                {
                    continue;
                }

                float centerDistance = Vector2.SqrMagnitude((Vector2)candidateTransform.position - searchCenter);
                if (distance < bestDistance - 0.001f
                    || (Mathf.Abs(distance - bestDistance) <= 0.001f && centerDistance < bestCenterDistance))
                {
                    bestDistance = distance;
                    bestCenterDistance = centerDistance;
                    bestTransform = candidateTransform;
                    bestCarryable = candidate;
                    bestPlayer = candidatePlayer;
                    bestBody = candidateBody;
                }
            }

            if (bestTransform == null || bestBody == null)
            {
                return;
            }

            ResolveGimmickSyncManager()?.PrepareLocalObjectPickup(bestTransform);
            heldTransform = bestTransform;
            heldObject = bestCarryable;
            heldPlayerController = bestPlayer;
            heldBody = bestBody;
            previousBodyType = heldBody.bodyType;
            previousGravityScale = heldBody.gravityScale;
            previousFreezeRotation = heldBody.freezeRotation;
            heldBody.bodyType = RigidbodyType2D.Kinematic;
            heldBody.gravityScale = 0f;
            heldBody.freezeRotation = true;
            heldBody.linearVelocity = Vector2.zero;
            heldBody.angularVelocity = 0f;

            heldColliders.Clear();
            heldColliderSet.Clear();
            heldCarrierColliderSet.Clear();
            heldColliderEnabledStates.Clear();
            heldColliderTriggerStates.Clear();
            heldTransform.GetComponentsInChildren(heldColliders);
            heldPlayerCarryProxy = bestPlayer != null
                ? CreateCarryProxy(
                    bestPlayer,
                    heldColliders,
                    null,
                    null,
                    null,
                    heldColliders.Count > CarryProxyColliderThreshold)
                : null;
            bool holdingKey = IsHeldGameplayKey();
            for (int i = 0; i < heldColliders.Count; i++)
            {
                Collider2D heldCollider = heldColliders[i];
                if (heldCollider != null)
                {
                    heldColliderSet.Add(heldCollider);
                }
                heldColliderEnabledStates.Add(heldCollider != null && heldCollider.enabled);
                heldColliderTriggerStates.Add(heldCollider != null && heldCollider.isTrigger);
                if (heldCollider == null)
                {
                    continue;
                }

                bool holdingPlayer = bestPlayer != null;
                if (holdingKey)
                {
                    // A key must keep valid world bounds while carried so the
                    // keyhole can test the real overlap. Trigger mode prevents it
                    // colliding with the carrier or terrain.
                    heldCollider.isTrigger = true;
                    heldCollider.enabled = true;
                }
                else if (holdingPlayer)
                {
                    heldCollider.isTrigger = i < heldColliderTriggerStates.Count
                        && heldColliderTriggerStates[i];
                    // Dense drawings can contain hundreds of line colliders. While
                    // carried, one approximate body prevents collider-pair spikes
                    // and feedback impulses without discarding the drawing itself.
                    heldCollider.enabled = heldPlayerCarryProxy == null
                        || heldCollider.isTrigger;
                }
                else
                {
                    heldCollider.enabled = false;
                }
            }

            if (bestPlayer != null)
            {
                for (int i = 0; i < playerColliders.Length; i++)
                {
                    if (playerColliders[i] != null)
                    {
                        heldCarrierColliderSet.Add(playerColliders[i]);
                    }
                }
                if (heldPlayerCarryProxy == null)
                {
                    SetCollisionIgnored(heldColliders, playerColliders, true);
                }
            }

            BringHeldObjectToFront();
            heldPlayerPreviousControlsEnabled = heldPlayerController != null
                && heldPlayerController.ControlsEnabled;
            heldPlayerController?.SetControlsEnabled(false);
            heldPlayerController?.SetFriendCarried(true);
            heldPlayerController?.SetHumanCarryStruggling(IsHuman());
            heldTransform.GetComponent<StageBomb>()?.NotifyPickedUp();
            heldTransform.GetComponent<StageGun>()?.SetHolder(this);
            heldTransform.GetComponent<StageBazooka>()?.SetHolder(this);
            heldTransform.GetComponent<StageFlashlight>()?.SetHolder(this);
            heldOnlinePlayerId = GetHeldOnlinePlayerId(heldPlayerController);
            if (!string.IsNullOrEmpty(heldOnlinePlayerId))
            {
                SendCarryEvent("pickup", Vector2.zero);
            }
            else if (heldObject != null)
            {
                ResolveGimmickSyncManager()?.BeginLocalObjectCarry(heldTransform);
            }
            GameSfx.PlayAt(SfxId.HumanLift, transform.position);
        }

        private static float GetClosestColliderDistance(Collider2D[] playerColliders, Collider2D targetCollider)
        {
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < playerColliders.Length; i++)
            {
                Collider2D playerCollider = playerColliders[i];
                if (playerCollider == null || !playerCollider.enabled || playerCollider.isTrigger || playerCollider == targetCollider)
                {
                    continue;
                }

                ColliderDistance2D distance = playerCollider.Distance(targetCollider);
                bestDistance = Mathf.Min(bestDistance, Mathf.Max(0f, distance.distance));
            }

            return bestDistance;
        }

        private static bool HasSolidRoomBarrier(Vector2 from, Vector2 to, Transform carrier, Transform candidate)
        {
            Vector2 delta = to - from;
            float distance = delta.magnitude;
            if (distance <= 0.01f) return false;
            // Query terrain directly. RaycastAll previously collected every line
            // collider in both dense cats and could stall on the F-key frame.
            RaycastHit2D hit = Physics2D.Raycast(from, delta / distance, distance, 1 << 6);
            return hit.collider != null && !hit.collider.isTrigger;
        }

        private static float GetClosestColliderDistance(Collider2D[] first, Collider2D[] second)
        {
            // Dense drawings can contain hundreds or thousands of line
            // colliders. An exact all-pairs query on the F-key frame scales as
            // n*m and can stall the game before the carry proxy even exists.
            if ((long)first.Length * second.Length > 1024
                && TryGetColliderBounds(first, out Bounds firstBounds)
                && TryGetColliderBounds(second, out Bounds secondBounds))
            {
                return GetBoundsDistance(firstBounds, secondBounds);
            }

            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < first.Length; i++)
            {
                Collider2D a = first[i];
                if (a == null || !a.enabled || a.isTrigger)
                {
                    continue;
                }

                for (int j = 0; j < second.Length; j++)
                {
                    Collider2D b = second[j];
                    if (b == null || !b.enabled || b.isTrigger)
                    {
                        continue;
                    }

                    ColliderDistance2D distance = a.Distance(b);
                    bestDistance = Mathf.Min(bestDistance, Mathf.Max(0f, distance.distance));
                }
            }

            return bestDistance;
        }

        private static float GetBoundsDistance(Bounds first, Bounds second)
        {
            float horizontal = Mathf.Max(
                0f,
                Mathf.Max(first.min.x - second.max.x, second.min.x - first.max.x));
            float vertical = Mathf.Max(
                0f,
                Mathf.Max(first.min.y - second.max.y, second.min.y - first.max.y));
            return Mathf.Sqrt(horizontal * horizontal + vertical * vertical);
        }

        private void PrepareHeldThrowAnchor()
        {
            // Update can run after a walking FixedUpdate but before LateUpdate has
            // moved the held object to the new hand position. Release from the
            // current anchor so neither the local nor host copy starts inside the
            // carrier's previous frame.
            if (heldTransform != null)
            {
                Vector3 releaseAnchor = GetHoldPosition();
                heldTransform.position = releaseAnchor;
                heldTransform.rotation = Quaternion.identity;
                if (heldBody != null)
                {
                    heldBody.position = releaseAnchor;
                    heldBody.rotation = 0f;
                }
                // A local avatar is positioned directly through its Rigidbody2D.
                // Nothing in its release path casts against that new pose before
                // the next physics step, so it needs no whole-scene sync here.
                if (heldPlayerController == null || heldBody == null
                    || stageManager == null || stageManager.IsOnlineStageActive)
                    Physics2D.SyncTransforms();
            }
        }

        private void ThrowHeld()
        {
            PrepareHeldThrowAnchor();
            float multiplier = heldObject != null ? heldObject.ThrowMultiplier : 1f;
            float currentThrowSpeed = GetCurrentThrowSpeed();
            if (IsHeldGameplayKey())
            {
                // Arm ink can raise the generic throw speed to roughly 77 units/s.
                // Keep puzzle keys controllable and on screen.
                currentThrowSpeed = Mathf.Clamp(currentThrowSpeed * 0.45f, 8f, 14f);
            }
            Vector2 throwDirection = hasDisplayedThrowDirection
                ? displayedThrowDirection
                : GetThrowDirection();
            Vector2 throwVelocity = throwDirection.normalized * currentThrowSpeed * multiplier;
            bool throwsTeammate = heldPlayerController != null
                && stageManager != null && stageManager.CanRecordStageAchievement && !stageManager.IsStageCleared;
            GameSfx.PlayAt(SfxId.HumanThrow, transform.position);
            if (!string.IsNullOrEmpty(heldOnlinePlayerId))
            {
                SendCarryEvent("throw", throwVelocity);
            }

            DropHeld(throwVelocity);
            if (throwsTeammate) SteamAchievements.RecordTeammateThrow();
        }

        private void DropHeld(Vector2 releaseVelocity)
        {
            if (heldTransform == null)
            {
                bool hasStaleHeldState = heldBody != null
                    || heldPlayerController != null
                    || heldObject != null
                    || !string.IsNullOrEmpty(heldOnlinePlayerId)
                    || heldColliders.Count > 0
                    || heldRenderers.Count > 0;
                if (!hasStaleHeldState)
                {
                    return;
                }

                // The carried avatar/object can be rebuilt by an online body sync
                // or destroyed by a stage gimmick before the release packet is
                // processed. Unity then makes the Transform compare as null while
                // the cached online id and physics state still remain. Clear every
                // cache here; otherwise our continuous player state keeps claiming
                // that we carry the other player and their controls stay disabled.
                ClearDestroyedHeldState(releaseVelocity);
                return;
            }

            StageGun releasedGun = heldTransform.GetComponent<StageGun>();
            releasedGun?.SetHolder(null);
            StageBazooka releasedBazooka = heldTransform.GetComponent<StageBazooka>();
            releasedBazooka?.SetHolder(null);
            StageFlashlight releasedFlashlight = heldTransform.GetComponent<StageFlashlight>();
            releasedFlashlight?.SetHolder(null);
            bodyBuilder?.SetCarryPose(false, GetFacingDirection(), transform.position);
            if (heldObject != null)
            {
                ResolveGimmickSyncManager()?.EndLocalObjectCarry(heldTransform, releaseVelocity);
            }
            Collider2D[] releasedColliders = heldColliders.ToArray();
            Collider2D releasedProxy = heldPlayerCarryProxy;
            bool releasedPlayer = heldPlayerController != null;
            bool onlinePlayerPair = releasedPlayer
                && stageManager != null
                && stageManager.IsOnlineStageActive;
            bool[] releasedEnabledStates = heldColliderEnabledStates.ToArray();
            bool[] releasedTriggerStates = heldColliderTriggerStates.ToArray();
            // OnDisable can run after the player GameObject has already become
            // inactive. Include inactive body colliders so ignored collision
            // pairs are still fully restored for the next retry/respawn.
            Collider2D[] carrierColliders = GetComponentsInChildren<Collider2D>(true);

            for (int i = 0; i < releasedColliders.Length; i++)
            {
                if (releasedColliders[i] != null)
                {
                    if (i < heldColliderTriggerStates.Count)
                    {
                        releasedColliders[i].isTrigger = heldColliderTriggerStates[i];
                    }
                    if (releasedProxy == null || releasedColliders[i].isTrigger)
                    {
                        releasedColliders[i].enabled = i < heldColliderEnabledStates.Count
                            ? heldColliderEnabledStates[i]
                            : true;
                    }
                }
            }
            RestoreHeldObjectRendering();
            if (releasedProxy == null && !onlinePlayerPair)
            {
                SetCollisionIgnored(releasedColliders, carrierColliders, true);
            }

            // Unity's destroyed Components remain non-null CLR references, so
            // null-conditional calls can still enter methods on a destroyed
            // native object. Use Unity's overloaded null check here.
            if (heldPlayerController != null)
            {
                heldPlayerController.SetFriendCarried(false);
                heldPlayerController.SetHumanCarryStruggling(false);
                heldPlayerController.ResetMotion();
                heldPlayerController.SetControlsEnabled(heldPlayerPreviousControlsEnabled);
            }
            if (heldBody != null)
            {
                heldBody.bodyType = previousBodyType;
                heldBody.gravityScale = previousGravityScale;
                heldBody.freezeRotation = previousFreezeRotation;
                heldBody.linearVelocity = releaseVelocity;
                // A hand-drawn player can have long, irregular limb colliders.
                // Spinning that entire collider set at object-throw angular speed
                // can wedge it into a wall and create a huge reverse impulse.
                heldBody.angularVelocity = heldPlayerController != null
                    ? 0f
                    : releaseVelocity.x * -18f;
            }
            heldPlayerController?.RecoverAfterCarryRelease();

            heldTransform = null;
            heldObject = null;
            heldPlayerController = null;
            heldPlayerPreviousControlsEnabled = false;
            heldBody = null;
            heldOnlinePlayerId = null;
            heldPlayerCarryProxy = null;
            hasDisplayedThrowDirection = false;
            heldColliders.Clear();
            heldColliderSet.Clear();
            heldCarrierColliderSet.Clear();
            heldColliderEnabledStates.Clear();
            heldColliderTriggerStates.Clear();
            SetThrowPreviewVisible(false);
            if (releasedProxy != null)
            {
                // Dense drawings use a trigger proxy while held. Restore their
                // real limbs immediately for terrain collision, but keep only the
                // thrower/player pairs ignored until the bodies have separated.
                // Otherwise the thrown body transfers its launch impulse back to
                // the thrower and lifts both characters.
                RestoreCarryProxySafely(
                    releasedProxy,
                    releasedColliders,
                    releasedEnabledStates,
                    releasedTriggerStates,
                    carrierColliders,
                    !onlinePlayerPair);
                if (!onlinePlayerPair)
                {
                    // Unity only records ignores for colliders participating in
                    // physics. Restore the real limbs before ignoring this pair.
                    SetCollisionIgnored(releasedColliders, carrierColliders, true);
                    RestoreReleasedCollisionsSafely(
                        releasedColliders,
                        carrierColliders,
                        releasedPlayer);
                }
            }
            else if (!onlinePlayerPair)
            {
                RestoreReleasedCollisionsSafely(
                    releasedColliders,
                    carrierColliders,
                    releasedPlayer);
            }
        }

        private void ClearDestroyedHeldState(Vector2 releaseVelocity)
        {
            bodyBuilder?.SetCarryPose(false, GetFacingDirection(), transform.position);
            RestoreHeldObjectRendering();

            heldPlayerController?.SetFriendCarried(false);
            heldPlayerController?.SetHumanCarryStruggling(false);
            heldPlayerController?.ResetMotion();
            heldPlayerController?.SetControlsEnabled(heldPlayerPreviousControlsEnabled);
            if (heldBody != null)
            {
                heldBody.bodyType = previousBodyType;
                heldBody.gravityScale = previousGravityScale;
                heldBody.freezeRotation = previousFreezeRotation;
                heldBody.linearVelocity = releaseVelocity;
            }

            heldTransform = null;
            heldObject = null;
            heldPlayerController = null;
            heldPlayerPreviousControlsEnabled = false;
            heldBody = null;
            heldOnlinePlayerId = null;
            heldPlayerCarryProxy = null;
            hasDisplayedThrowDirection = false;
            heldColliders.Clear();
            heldColliderSet.Clear();
            heldCarrierColliderSet.Clear();
            heldColliderEnabledStates.Clear();
            heldColliderTriggerStates.Clear();
            SetThrowPreviewVisible(false);
        }

        private bool IsHeldGameplayKey()
        {
            StageEditorObject stageObject = heldTransform != null
                ? heldTransform.GetComponent<StageEditorObject>()
                : null;
            return stageObject != null && stageObject.type == StageObjectType.Key;
        }

        private void BringHeldObjectToFront()
        {
            heldRenderers.Clear();
            heldRendererSortingOrders.Clear();
            heldRendererEnabledStates.Clear();
            if (heldObject == null || heldTransform == null)
            {
                return;
            }

            heldTransform.GetComponentsInChildren(true, heldRenderers);
            for (int i = 0; i < heldRenderers.Count; i++)
            {
                Renderer renderer = heldRenderers[i];
                heldRendererSortingOrders.Add(renderer != null ? renderer.sortingOrder : 0);
                heldRendererEnabledStates.Add(renderer != null && renderer.enabled);
                if (renderer != null)
                {
                    renderer.enabled = true;
                    renderer.sortingOrder += 100;
                }
            }
        }

        private void RestoreHeldObjectRendering()
        {
            for (int i = 0; i < heldRenderers.Count; i++)
            {
                Renderer renderer = heldRenderers[i];
                if (renderer == null)
                {
                    continue;
                }

                if (i < heldRendererSortingOrders.Count)
                {
                    renderer.sortingOrder = heldRendererSortingOrders[i];
                }
                if (i < heldRendererEnabledStates.Count)
                {
                    renderer.enabled = heldRendererEnabledStates[i];
                }
            }

            heldRenderers.Clear();
            heldRendererSortingOrders.Clear();
            heldRendererEnabledStates.Clear();
        }

        public void ForceDrop()
        {
            ClearSlimeSpikeEffects();
            DetachSlimeFromFriend(false);
            DetachCatFromObject(false);
            if (!string.IsNullOrEmpty(heldOnlinePlayerId))
            {
                SendCarryEvent("drop", Vector2.zero);
            }

            DropHeld(Vector2.zero);
        }

        private Vector3 GetHoldPosition()
        {
            int direction = GetFacingDirection();
            if (bodyBuilder != null)
            {
                return bodyBuilder.GetCarryAnchorWorld(direction);
            }

            return transform.position + new Vector3(direction * 0.55f, 1.15f, 0f);
        }

        private Vector3 GetPickupSearchCenter()
        {
            int direction = GetFacingDirection();
            if (TryGetPlayerBounds(out Bounds bounds))
            {
                return new Vector3(
                    bounds.center.x + direction * (bounds.extents.x + 0.45f),
                    bounds.center.y,
                    transform.position.z);
            }

            return transform.position + new Vector3(direction * 0.75f, 0.35f, 0f);
        }

        private bool TryGetPlayerBounds(out Bounds bounds)
        {
            bool hasBounds = false;
            bounds = new Bounds(transform.position, Vector3.zero);
            Collider2D[] colliders = GetComponentsInChildren<Collider2D>();
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || !collider.enabled || collider.isTrigger || !collider.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = collider.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            return hasBounds;
        }

        private int GetFacingDirection()
        {
            return playerController != null ? playerController.FacingDirection : 1;
        }

        private bool IsHuman()
        {
            return abilityController == null || abilityController.CurrentProfile.Species == DrawManager.Species.Human;
        }

        private bool IsSlime()
        {
            return abilityController != null
                && abilityController.CurrentProfile.Species == DrawManager.Species.Slime;
        }

        private bool IsCat()
        {
            return abilityController != null
                && abilityController.CurrentProfile.Species == DrawManager.Species.Cat;
        }

        private bool IsBird()
        {
            return abilityController != null
                && abilityController.CurrentProfile.Species == DrawManager.Species.Bird;
        }

        private bool IsFriendCarrier()
        {
            return IsCat() || IsBird();
        }

        private SfxId GetFriendAttachSfx()
        {
            if (IsCat()) return SfxId.CatClawAttach;
            if (IsBird()) return SfxId.BirdFlap;
            return SfxId.SlimeStick;
        }

        private SfxId GetFriendReleaseSfx()
        {
            if (IsCat()) return SfxId.CatClawRelease;
            if (IsBird()) return SfxId.BirdFlap;
            return SfxId.SlimeRelease;
        }

        private bool CanAttachToFriend()
        {
            return IsFriendCarrier();
        }

        private Vector2 GetThrowDirection()
        {
            float phase = Mathf.PingPong(Time.time * throwAimSpeed, 1f);
            float angle = Mathf.Lerp(88f, -88f, phase) * Mathf.Deg2Rad;
            int direction = GetFacingDirection();
            return new Vector2(direction * Mathf.Cos(angle), Mathf.Sin(angle)).normalized;
        }

        private void CreateThrowPreview()
        {
            GameObject root = new GameObject("ThrowDirectionPreview");
            root.transform.SetParent(transform, false);

            throwPreviewLine = CreatePreviewLine("ThrowDirectionLine", root.transform, 0.055f);
            throwPreviewHeadA = CreatePreviewLine("ThrowDirectionHeadA", root.transform, 0.045f);
            throwPreviewHeadB = CreatePreviewLine("ThrowDirectionHeadB", root.transform, 0.045f);
            SetThrowPreviewVisible(false);
        }

        private void CreateSlimeAttachmentVisual()
        {
            GameObject root = new GameObject("SlimeFriendAttachmentVisual");
            root.transform.SetParent(transform, false);

            GameObject bridgeObject = new GameObject("SlimeFriendGooBridge");
            bridgeObject.transform.SetParent(root.transform, false);
            slimeAttachBridge = bridgeObject.AddComponent<LineRenderer>();
            slimeAttachBridge.useWorldSpace = true;
            slimeAttachBridge.positionCount = 3;
            slimeAttachBridge.numCapVertices = 8;
            slimeAttachBridge.numCornerVertices = 8;
            slimeAttachBridge.sortingOrder = 220;
            slimeAttachBridge.sharedMaterial = GetPreviewMaterial();

            GameObject ringObject = new GameObject("SlimeFriendContactRing");
            ringObject.transform.SetParent(root.transform, false);
            slimeAttachRing = ringObject.AddComponent<LineRenderer>();
            slimeAttachRing.useWorldSpace = true;
            slimeAttachRing.loop = true;
            slimeAttachRing.positionCount = 24;
            slimeAttachRing.numCapVertices = 5;
            slimeAttachRing.numCornerVertices = 5;
            slimeAttachRing.sortingOrder = 221;
            slimeAttachRing.sharedMaterial = GetPreviewMaterial();

            for (int i = 0; i < catClawLines.Length; i++)
            {
                GameObject clawObject = new GameObject("CatFriendClaw" + (i + 1));
                clawObject.transform.SetParent(root.transform, false);
                LineRenderer claw = clawObject.AddComponent<LineRenderer>();
                claw.useWorldSpace = true;
                claw.positionCount = 4;
                claw.numCapVertices = 6;
                claw.numCornerVertices = 5;
                claw.sortingOrder = 222 + i;
                claw.sharedMaterial = GetPreviewMaterial();
                catClawLines[i] = claw;
            }
            for (int i = 0; i < birdBeakLines.Length; i++)
            {
                GameObject beakObject = new GameObject("BirdFriendBeak" + (i + 1));
                beakObject.transform.SetParent(root.transform, false);
                LineRenderer beak = beakObject.AddComponent<LineRenderer>();
                beak.useWorldSpace = true;
                beak.positionCount = 3;
                beak.numCapVertices = 6;
                beak.numCornerVertices = 5;
                beak.sortingOrder = 226 + i;
                beak.sharedMaterial = GetPreviewMaterial();
                birdBeakLines[i] = beak;
            }
            SetSlimeAttachmentVisualVisible(false);
        }

        private void UpdateFriendAttachmentVisual(PlayerController2D target, bool useAttachedAnchor)
        {
            if (IsBird())
            {
                UpdateBirdAttachmentVisual(target, useAttachedAnchor);
            }
            else if (IsCat())
            {
                UpdateCatAttachmentVisual(target, useAttachedAnchor);
            }
            else
            {
                UpdateSlimeAttachmentVisual(target, useAttachedAnchor);
            }
        }

        private void UpdateBirdAttachmentVisual(PlayerController2D target, bool useAttachedAnchor)
        {
            if (target == null)
            {
                SetSlimeAttachmentVisualVisible(false);
                return;
            }
            if (slimeAttachBridge != null) slimeAttachBridge.enabled = false;
            if (slimeAttachRing != null) slimeAttachRing.enabled = false;
            for (int i = 0; i < catClawLines.Length; i++)
            {
                if (catClawLines[i] != null) catClawLines[i].enabled = false;
            }

            Bounds birdBounds = new Bounds(transform.position, new Vector3(0.9f, 0.7f, 0f));
            TryGetSolidBounds(playerController, out birdBounds);
            Bounds targetBounds = new Bounds(target.transform.position, Vector3.one * 0.5f);
            TryGetSolidBounds(target, out targetBounds);
            float facing = GetFacingDirection();
            Vector3 beakBase = new Vector3(
                birdBounds.center.x + facing * birdBounds.extents.x * 0.72f,
                birdBounds.center.y + birdBounds.extents.y * 0.28f,
                transform.position.z);
            Vector3 contact = useAttachedAnchor
                ? targetBounds.center + Vector3.up * targetBounds.extents.y
                : targetBounds.ClosestPoint(beakBase);
            DrawBirdBeak(beakBase, contact, facing);
            DrawBirdPeckContact(contact);
        }

        private void UpdateBirdObjectAttachmentVisual()
        {
            if (catClawedObject == null)
            {
                SetSlimeAttachmentVisualVisible(false);
                return;
            }
            if (slimeAttachBridge != null) slimeAttachBridge.enabled = false;
            if (slimeAttachRing != null) slimeAttachRing.enabled = false;
            for (int i = 0; i < catClawLines.Length; i++)
            {
                if (catClawLines[i] != null) catClawLines[i].enabled = false;
            }

            Bounds birdBounds = new Bounds(transform.position, new Vector3(0.9f, 0.7f, 0f));
            TryGetSolidBounds(playerController, out birdBounds);
            float facing = GetFacingDirection();
            Vector3 beakBase = new Vector3(
                birdBounds.center.x + facing * birdBounds.extents.x * 0.72f,
                birdBounds.center.y + birdBounds.extents.y * 0.28f,
                transform.position.z);
            Bounds objectBounds = GetSolidBounds(catClawedObject.gameObject);
            Vector3 contact = objectBounds.ClosestPoint(beakBase);
            DrawBirdBeak(beakBase, contact, facing);
            DrawBirdPeckContact(contact);
        }

        private void DrawBirdBeak(Vector3 beakBase, Vector3 contact, float facing)
        {
            Vector3 forward = (contact - beakBase).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.right * facing;
            Vector3 normal = new Vector3(-forward.y, forward.x, 0f);
            Color beakColor = new Color(1f, 0.65f, 0.12f, 0.96f);
            float peckAge = Time.unscaledTime - birdPeckStartedAt;
            bool pecking = peckAge >= 0f && peckAge < 0.42f;
            float strike = 1f;
            float jawSpread;
            if (pecking)
            {
                // Two quick handwritten jabs: open on the pull-back and snap
                // shut as the beak reaches the contact point.
                float cycle = Mathf.Repeat(peckAge / 0.21f, 1f);
                strike = Mathf.Sin(cycle * Mathf.PI);
                strike = 1f - Mathf.Pow(1f - strike, 3f);
                jawSpread = Mathf.Lerp(0.17f, 0.025f, strike);
            }
            else
            {
                strike = 1f;
                jawSpread = 0.035f + Mathf.Sin(Time.unscaledTime * 9f) * 0.012f;
            }
            Vector3 animatedContact = Vector3.Lerp(
                beakBase + forward * Mathf.Min(0.24f, Vector3.Distance(beakBase, contact) * 0.35f),
                contact,
                pecking ? Mathf.Lerp(0.48f, 1f, strike) : 1f);
            for (int i = 0; i < birdBeakLines.Length; i++)
            {
                LineRenderer beak = birdBeakLines[i];
                if (beak == null) continue;
                float side = i == 0 ? 1f : -1f;
                Vector3 jaw = beakBase + forward * 0.08f + normal * side * jawSpread;
                Vector3 tip = animatedContact + normal * side * Mathf.Min(0.028f, jawSpread * 0.4f);
                beak.enabled = true;
                beak.startWidth = pecking ? 0.095f : 0.075f;
                beak.endWidth = pecking ? 0.045f : 0.035f;
                beak.startColor = beakColor;
                beak.endColor = beakColor;
                beak.SetPosition(0, beakBase);
                beak.SetPosition(1, jaw);
                beak.SetPosition(2, tip);
            }
        }

        private void DrawBirdPeckContact(Vector3 contact)
        {
            if (slimeAttachRing == null) return;
            float age = Time.unscaledTime - birdPeckStartedAt;
            if (age < 0f || age >= 0.48f)
            {
                slimeAttachRing.enabled = false;
                return;
            }

            float progress = Mathf.Clamp01(age / 0.48f);
            float pulse = Mathf.Sin(progress * Mathf.PI);
            Color color = new Color(1f, 0.72f, 0.12f, (1f - progress) * 0.9f);
            slimeAttachRing.enabled = true;
            slimeAttachRing.startWidth = Mathf.Lerp(0.10f, 0.035f, progress);
            slimeAttachRing.endWidth = slimeAttachRing.startWidth;
            slimeAttachRing.startColor = color;
            slimeAttachRing.endColor = color;
            float radius = Mathf.Lerp(0.10f, 0.48f, progress) * (0.82f + pulse * 0.18f);
            for (int i = 0; i < slimeAttachRing.positionCount; i++)
            {
                float angle = i / (float)slimeAttachRing.positionCount * Mathf.PI * 2f;
                float wobble = 1f + Mathf.Sin(angle * 5f + birdPeckStartedAt * 7f) * 0.08f;
                slimeAttachRing.SetPosition(i, contact
                    + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius * wobble);
            }
        }

        private void PlayBirdPeckBurst(PlayerController2D target)
        {
            if (target == null) return;
            Vector3 birdCenter = transform.position;
            if (TryGetSolidBounds(playerController, out Bounds birdBounds)) birdCenter = birdBounds.center;
            Bounds targetBounds = new Bounds(target.transform.position, Vector3.one * 0.5f);
            if (TryGetSolidBounds(target, out Bounds measuredTargetBounds)) targetBounds = measuredTargetBounds;
            PlayBirdPeckBurstAt(targetBounds.ClosestPoint(birdCenter));
        }

        private void PlayBirdPeckBurst(GameObject target)
        {
            if (target == null) return;
            Vector3 birdCenter = transform.position;
            if (TryGetSolidBounds(playerController, out Bounds birdBounds)) birdCenter = birdBounds.center;
            PlayBirdPeckBurstAt(GetSolidBounds(target).ClosestPoint(birdCenter));
        }

        private void PlayBirdPeckBurstAt(Vector3 contact)
        {
            birdPeckStartedAt = Time.unscaledTime;
            Vector3 birdCenter = transform.position;
            if (TryGetSolidBounds(playerController, out Bounds birdBounds)) birdCenter = birdBounds.center;
            Vector3 towardTarget = contact - birdCenter;
            if (towardTarget.sqrMagnitude < 0.001f) towardTarget = Vector3.right * GetFacingDirection();
            towardTarget.Normalize();
            Vector3 perpendicular = new Vector3(-towardTarget.y, towardTarget.x, 0f);

            Color birdColor = bodyBuilder != null
                ? bodyBuilder.PlayerColor
                : new Color(0.2f, 0.65f, 1f, 1f);
            GameObject root = new GameObject("Bird Peck Burst");
            root.transform.SetParent(transform, true);
            LineRenderer[] strokes = new LineRenderer[9];
            for (int i = 0; i < strokes.Length; i++)
            {
                float lane = i - (strokes.Length - 1) * 0.5f;
                float spread = lane * 0.16f;
                Vector3 direction = (towardTarget * 0.45f + perpendicular * spread).normalized;
                float length = 0.30f + 0.07f * (i % 3);
                GameObject strokeObject = new GameObject("Crayon Peck Feather " + (i + 1));
                strokeObject.transform.SetParent(root.transform, false);
                LineRenderer stroke = strokeObject.AddComponent<LineRenderer>();
                stroke.useWorldSpace = true;
                stroke.positionCount = 3;
                stroke.numCapVertices = 5;
                stroke.numCornerVertices = 4;
                stroke.sortingOrder = 236 + i;
                stroke.sharedMaterial = GetPreviewMaterial();
                stroke.startWidth = i % 2 == 0 ? 0.085f : 0.06f;
                stroke.endWidth = 0.018f;
                stroke.startColor = Color.Lerp(new Color(1f, 0.7f, 0.1f, 1f), birdColor, 0.28f);
                stroke.endColor = Color.Lerp(birdColor, Color.white, 0.35f);
                Vector3 start = contact - towardTarget * 0.05f + perpendicular * spread * 0.18f;
                stroke.SetPosition(0, start);
                stroke.SetPosition(1, start + direction * length * 0.58f
                    + perpendicular * (i % 2 == 0 ? 0.04f : -0.04f));
                stroke.SetPosition(2, start + direction * length);
                strokes[i] = stroke;
            }

            Destroy(root, 0.48f);
            StartCoroutine(FadeCatScratch(strokes, 0.44f));
        }

        private void UpdateCatAttachmentVisual(PlayerController2D target, bool useAttachedAnchor)
        {
            if (target == null)
            {
                SetSlimeAttachmentVisualVisible(false);
                return;
            }
            for (int i = 0; i < birdBeakLines.Length; i++)
            {
                if (birdBeakLines[i] != null) birdBeakLines[i].enabled = false;
            }

            Vector3 catCenter = transform.position;
            if (TryGetSolidBounds(playerController, out Bounds catBounds)) catCenter = catBounds.center;
            Vector3 targetCenter = target.transform.position;
            Bounds targetBounds = new Bounds(targetCenter, Vector3.one * 0.5f);
            if (TryGetSolidBounds(target, out Bounds measuredBounds))
            {
                targetBounds = measuredBounds;
                targetCenter = measuredBounds.center;
            }
            Vector3 contact = targetBounds.ClosestPoint(catCenter);
            DrawCatGripAura(catCenter, contact);
            DrawCatClaws(catCenter, contact);
        }

        private void UpdateCatObjectAttachmentVisual()
        {
            if (catClawedObject == null)
            {
                SetSlimeAttachmentVisualVisible(false);
                return;
            }
            if (slimeAttachBridge != null) slimeAttachBridge.enabled = false;
            if (slimeAttachRing != null) slimeAttachRing.enabled = false;
            for (int i = 0; i < birdBeakLines.Length; i++)
            {
                if (birdBeakLines[i] != null) birdBeakLines[i].enabled = false;
            }

            Vector3 catCenter = transform.position;
            if (TryGetSolidBounds(playerController, out Bounds catBounds)) catCenter = catBounds.center;
            Bounds objectBounds = GetSolidBounds(catClawedObject.gameObject);
            Vector3 contact = objectBounds.ClosestPoint(catCenter);
            DrawCatClaws(catCenter, contact);
        }

        private void DrawCatClaws(Vector3 catCenter, Vector3 contact)
        {
            Vector3 direction = contact - catCenter;
            if (direction.sqrMagnitude < 0.001f) direction = Vector3.right;
            direction.Normalize();
            Vector3 perpendicular = new Vector3(-direction.y, direction.x, 0f);
            Color clawColor = bodyBuilder != null
                ? Color.Lerp(bodyBuilder.PlayerColor, new Color(0.22f, 0.1f, 0.04f, 1f), 0.48f)
                : new Color(0.7f, 0.25f, 0.08f, 1f);
            float pulse = 0.5f + Mathf.Sin(Time.unscaledTime * 10f) * 0.5f;
            for (int i = 0; i < catClawLines.Length; i++)
            {
                LineRenderer claw = catClawLines[i];
                if (claw == null) continue;
                float lane = i - (catClawLines.Length - 1) * 0.5f;
                float laneScale = lane / Mathf.Max(1f, (catClawLines.Length - 1) * 0.5f);
                Vector3 start = catCenter + perpendicular * laneScale * 0.24f;
                Vector3 knuckle = Vector3.Lerp(start, contact, 0.5f)
                    + perpendicular * laneScale * Mathf.Lerp(0.08f, 0.15f, pulse);
                Vector3 tip = contact + perpendicular * laneScale * 0.22f - direction * 0.02f;
                Vector3 hook = tip - direction * Mathf.Lerp(0.12f, 0.21f, pulse)
                    - perpendicular * laneScale * 0.05f;
                claw.enabled = true;
                claw.startWidth = Mathf.Lerp(0.075f, 0.105f, pulse);
                claw.endWidth = 0.045f;
                claw.startColor = clawColor;
                claw.endColor = clawColor;
                claw.SetPosition(0, start);
                claw.SetPosition(1, knuckle);
                claw.SetPosition(2, tip);
                claw.SetPosition(3, hook);
            }
        }

        private void DrawCatGripAura(Vector3 catCenter, Vector3 contact)
        {
            Color catColor = bodyBuilder != null
                ? bodyBuilder.PlayerColor
                : new Color(1f, 0.48f, 0.12f, 1f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);
            Vector3 delta = contact - catCenter;
            Vector3 perpendicular = delta.sqrMagnitude > 0.001f
                ? new Vector3(-delta.y, delta.x, 0f).normalized
                : Vector3.up;

            if (slimeAttachBridge != null)
            {
                slimeAttachBridge.enabled = true;
                slimeAttachBridge.startWidth = Mathf.Lerp(0.06f, 0.1f, pulse);
                slimeAttachBridge.endWidth = Mathf.Lerp(0.1f, 0.15f, pulse);
                slimeAttachBridge.startColor = Color.Lerp(catColor, Color.white, 0.18f);
                slimeAttachBridge.endColor = new Color(1f, 0.78f, 0.18f, 0.95f);
                slimeAttachBridge.SetPosition(0, catCenter);
                slimeAttachBridge.SetPosition(1, Vector3.Lerp(catCenter, contact, 0.58f)
                    + perpendicular * Mathf.Lerp(-0.08f, 0.1f, pulse));
                slimeAttachBridge.SetPosition(2, contact);
            }

            if (slimeAttachRing == null) return;
            slimeAttachRing.enabled = true;
            slimeAttachRing.startWidth = Mathf.Lerp(0.06f, 0.095f, pulse);
            slimeAttachRing.endWidth = slimeAttachRing.startWidth;
            slimeAttachRing.startColor = Color.Lerp(catColor, new Color(1f, 0.82f, 0.2f, 1f), 0.45f);
            slimeAttachRing.endColor = slimeAttachRing.startColor;
            float radius = Mathf.Lerp(0.25f, 0.34f, pulse);
            for (int i = 0; i < slimeAttachRing.positionCount; i++)
            {
                float angle = i / (float)slimeAttachRing.positionCount * Mathf.PI * 2f;
                float clawBurst = 1f + Mathf.Max(0f, Mathf.Sin(angle * 5f + Time.unscaledTime * 7f)) * 0.22f;
                slimeAttachRing.SetPosition(i, contact
                    + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius * clawBurst);
            }
        }

        private void PlayCatGrabBurst(PlayerController2D target)
        {
            if (target == null) return;
            Vector3 catCenter = transform.position;
            if (TryGetSolidBounds(playerController, out Bounds catBounds)) catCenter = catBounds.center;
            Bounds targetBounds = new Bounds(target.transform.position, Vector3.one * 0.5f);
            if (TryGetSolidBounds(target, out Bounds measuredTargetBounds)) targetBounds = measuredTargetBounds;
            Vector3 contact = targetBounds.ClosestPoint(catCenter);
            Color catColor = bodyBuilder != null ? bodyBuilder.PlayerColor : new Color(1f, 0.48f, 0.12f, 1f);
            GameObject root = new GameObject("Cat Grab Burst");
            root.transform.SetParent(transform, true);
            LineRenderer[] rays = new LineRenderer[8];
            for (int i = 0; i < rays.Length; i++)
            {
                float angle = i / (float)rays.Length * Mathf.PI * 2f + 0.18f;
                Vector3 radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                GameObject rayObject = new GameObject("Crayon Grip Spark " + (i + 1));
                rayObject.transform.SetParent(root.transform, false);
                LineRenderer ray = rayObject.AddComponent<LineRenderer>();
                ray.useWorldSpace = true;
                ray.positionCount = 3;
                ray.numCapVertices = 5;
                ray.sortingOrder = 232 + i;
                ray.sharedMaterial = GetPreviewMaterial();
                ray.startWidth = 0.09f;
                ray.endWidth = 0.025f;
                ray.startColor = Color.Lerp(catColor, Color.white, 0.28f);
                ray.endColor = new Color(1f, 0.82f, 0.2f, 0.95f);
                ray.SetPosition(0, contact + radial * 0.18f);
                ray.SetPosition(1, contact + radial * 0.38f
                    + new Vector3(-radial.y, radial.x, 0f) * 0.04f);
                ray.SetPosition(2, contact + radial * 0.62f);
                rays[i] = ray;
            }
            Destroy(root, 0.38f);
            StartCoroutine(FadeCatScratch(rays, 0.34f));
        }

        private bool TryScratchEnemy()
        {
            StageBlockBreakerEnemy[] enemies = Object.FindObjectsByType<StageBlockBreakerEnemy>(FindObjectsSortMode.None);
            StageEnemyCharacter[] placedEnemies = Object.FindObjectsByType<StageEnemyCharacter>(FindObjectsSortMode.None);
            StageValueCrate[] valueCrates = Object.FindObjectsByType<StageValueCrate>(FindObjectsSortMode.None);
            StageCatEscapeScratchTarget[] escapeTargets = Object.FindObjectsByType<StageCatEscapeScratchTarget>(FindObjectsSortMode.None);
            StageBomb[] bombs = Object.FindObjectsByType<StageBomb>(FindObjectsSortMode.None);
            StageMirrorFinalBossController mirrorBattle = Object.FindFirstObjectByType<StageMirrorFinalBossController>();
            if (mirrorBattle != null)
            {
                float mirrorFrontLegInk = abilityController != null
                    ? abilityController.CurrentProfile.CatFrontLegInk
                    : 0f;
                float mirrorRange = PlayerController2D.CalculateCatScratchRangeMultiplier(mirrorFrontLegInk);
                if (mirrorBattle.TryPlayerCatScratch(playerController, mirrorRange)) return true;
            }
            if (enemies.Length == 0 && placedEnemies.Length == 0
                && valueCrates.Length == 0 && escapeTargets.Length == 0 && bombs.Length == 0) return false;

            Bounds catBounds = new Bounds(transform.position, Vector3.one);
            if (!TryGetSolidBounds(playerController, out catBounds))
            {
                catBounds = new Bounds(transform.position, Vector3.one);
            }
            Collider2D[] ownColliders = GetComponentsInChildren<Collider2D>(false);
            float facing = GetFacingDirection();
            StageBlockBreakerEnemy closestEnemy = null;
            StageEnemyCharacter closestPlacedEnemy = null;
            StageValueCrate closestValueCrate = null;
            StageCatEscapeScratchTarget closestEscapeTarget = null;
            StageBomb closestBomb = null;
            float closestDistance = float.PositiveInfinity;
            float frontLegInk = abilityController != null
                ? abilityController.CurrentProfile.CatFrontLegInk
                : 0f;
            float rangeMultiplier = PlayerController2D.CalculateCatScratchRangeMultiplier(frontLegInk);
            float scratchReach = Mathf.Max(1.35f, catBounds.extents.x * 0.55f + 0.9f) * rangeMultiplier;
            for (int i = 0; i < enemies.Length; i++)
            {
                StageBlockBreakerEnemy enemy = enemies[i];
                if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;
                Collider2D enemyCollider = enemy.GetComponent<Collider2D>();
                if (enemyCollider == null) continue;
                Vector2 towardEnemy = (Vector2)enemyCollider.bounds.center - (Vector2)catBounds.center;
                if (towardEnemy.x * facing < -0.2f) continue;
                float distance = GetClosestColliderDistance(ownColliders, enemyCollider);
                if (distance <= scratchReach && distance < closestDistance)
                {
                    closestDistance = distance;
                    closestEnemy = enemy;
                    closestPlacedEnemy = null;
                    closestValueCrate = null;
                    closestEscapeTarget = null;
                    closestBomb = null;
                }
            }
            for (int i = 0; i < placedEnemies.Length; i++)
            {
                StageEnemyCharacter enemy = placedEnemies[i];
                if (enemy == null || enemy.IsDefeated || !enemy.gameObject.activeInHierarchy) continue;
                Collider2D enemyCollider = enemy.GetComponent<Collider2D>();
                if (enemyCollider == null) continue;
                Vector2 towardEnemy = (Vector2)enemyCollider.bounds.center - (Vector2)catBounds.center;
                if (towardEnemy.x * facing < -0.2f) continue;
                float distance = GetClosestColliderDistance(ownColliders, enemyCollider);
                if (distance <= scratchReach && distance < closestDistance)
                {
                    closestDistance = distance;
                    closestEnemy = null;
                    closestPlacedEnemy = enemy;
                    closestValueCrate = null;
                    closestEscapeTarget = null;
                    closestBomb = null;
                }
            }
            for (int i = 0; i < valueCrates.Length; i++)
            {
                StageValueCrate crate = valueCrates[i];
                if (crate == null || crate.IsBroken || !crate.gameObject.activeInHierarchy) continue;
                Collider2D crateCollider = crate.GetComponentInChildren<Collider2D>();
                if (crateCollider == null) continue;
                Vector2 towardCrate = (Vector2)crateCollider.bounds.center - (Vector2)catBounds.center;
                if (towardCrate.x * facing < -0.2f) continue;
                float distance = GetClosestColliderDistance(ownColliders, crateCollider);
                if (distance <= scratchReach && distance < closestDistance)
                {
                    closestDistance = distance;
                    closestEnemy = null;
                    closestPlacedEnemy = null;
                    closestValueCrate = crate;
                    closestEscapeTarget = null;
                    closestBomb = null;
                }
            }
            for (int i = 0; i < escapeTargets.Length; i++)
            {
                StageCatEscapeScratchTarget target = escapeTargets[i];
                if (target == null || target.IsBroken || !target.gameObject.activeInHierarchy) continue;
                Collider2D targetCollider = target.GetComponentInChildren<Collider2D>();
                if (targetCollider == null) continue;
                Vector2 towardTarget = (Vector2)targetCollider.bounds.center - (Vector2)catBounds.center;
                if (towardTarget.x * facing < -0.2f) continue;
                float distance = GetClosestColliderDistance(ownColliders, targetCollider);
                if (distance <= scratchReach && distance < closestDistance)
                {
                    closestDistance = distance;
                    closestEnemy = null;
                    closestPlacedEnemy = null;
                    closestValueCrate = null;
                    closestEscapeTarget = target;
                    closestBomb = null;
                }
            }
            for (int i = 0; i < bombs.Length; i++)
            {
                StageBomb bomb = bombs[i];
                if (bomb == null || bomb.HasExploded || !bomb.gameObject.activeInHierarchy) continue;
                Collider2D bombCollider = bomb.GetComponentInChildren<Collider2D>();
                if (bombCollider == null) continue;
                Vector2 towardBomb = (Vector2)bombCollider.bounds.center - (Vector2)catBounds.center;
                if (towardBomb.x * facing < -0.2f) continue;
                float distance = GetClosestColliderDistance(ownColliders, bombCollider);
                if (distance <= scratchReach && distance < closestDistance)
                {
                    closestDistance = distance;
                    closestEnemy = null;
                    closestPlacedEnemy = null;
                    closestValueCrate = null;
                    closestEscapeTarget = null;
                    closestBomb = bomb;
                }
            }
            if (closestEnemy == null && closestPlacedEnemy == null
                && closestValueCrate == null && closestEscapeTarget == null && closestBomb == null) return false;
            if (closestEnemy != null) closestEnemy.HitByCatScratch();
            else if (closestPlacedEnemy != null) closestPlacedEnemy.HitByCatScratch();
            else if (closestValueCrate != null) closestValueCrate.Hit(closestValueCrate.transform.position, playerController);
            else if (closestEscapeTarget != null) closestEscapeTarget.HitByCatScratch(playerController);
            else closestBomb.TriggerFromCatScratch();
            return true;
        }

        internal bool TryCatScratchForTest()
        {
            return IsCat() && TryScratchEnemy();
        }

        internal bool PressCatScratchForScript() => IsCat() && UseCatScratch();

        internal bool ApplyRemoteCoinCrusherScratch()
        {
            if (!IsCat() || Time.time < nextCatScratchTime) return false;
            nextCatScratchTime = Time.time + CatScratchCooldown;
            return TryScratchEnemy();
        }

        private bool UseCatScratch()
        {
            if (Time.time < nextCatScratchTime) return false;
            nextCatScratchTime = Time.time + CatScratchCooldown;
            PlayCatScratchEffect();
            if (!TryScratchEnemy()) return false;
            catScratchConsumesHold = true;
            DetachSlimeFromFriend(false);
            DetachCatFromObject(false);
            return true;
        }

        private void UseSlimeSpike(Vector2 direction, bool broadcast)
        {
            direction = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.up;
            PlaySlimeSpikeEffect(direction, broadcast);
            HitEnemiesWithSlimeSpike(direction);
            HitPlayersWithSlimeSpike(direction, false);
        }

        private Vector2 GetSlimeSpikeDirection()
        {
            Vector2 origin = transform.position;
            Bounds slimeBounds = new Bounds(transform.position, Vector3.one);
            if (TryGetSolidBounds(playerController, out slimeBounds)) origin = slimeBounds.center;

            Vector2 inputAim = playerController != null
                ? playerController.ReadLocalAimDirection()
                : Vector2.zero;
            if (inputAim.sqrMagnitude >= 0.01f) return inputAim.normalized;
            LocalPlayerInputBinding binding = playerController != null ? playerController.InputBinding : null;
            if (binding != null && !binding.UsesLegacyKeyboardMouse)
                return Vector2.right * GetFacingDirection();

            Camera gameCamera = Camera.main;
            if (gameCamera == null) return Vector2.up;
            Vector3 mouseWorld = gameCamera.ScreenToWorldPoint(Input.mousePosition);
            Vector2 direction = (Vector2)mouseWorld - origin;
            return direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.up;
        }

        internal void GetSlimeSpikeGeometry(
            Vector2 direction,
            out Bounds slimeBounds,
            out Vector2 basePoint,
            out Vector2 attackCenter,
            out Vector2 attackSize,
            out float attackAngle)
        {
            slimeBounds = new Bounds(transform.position, Vector3.one);
            if (!TryGetSolidBounds(playerController, out slimeBounds))
                slimeBounds = new Bounds(transform.position, Vector3.one);

            direction = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.up;
            float slimeInk = abilityController != null ? abilityController.CurrentProfile.SlimeInk : 0f;
            float length = PlayerController2D.CalculateSlimeSpikeLength(slimeInk);
            Vector2 half = slimeBounds.extents;
            Vector2 perpendicular = new Vector2(-direction.y, direction.x);
            float bodyWidthAcrossAttack = 2f * (Mathf.Abs(perpendicular.x) * half.x
                + Mathf.Abs(perpendicular.y) * half.y);
            float width = Mathf.Max(0.9f, bodyWidthAcrossAttack * 0.82f);
            float xDistance = Mathf.Abs(direction.x) > 0.001f
                ? half.x / Mathf.Abs(direction.x)
                : float.PositiveInfinity;
            float yDistance = Mathf.Abs(direction.y) > 0.001f
                ? half.y / Mathf.Abs(direction.y)
                : float.PositiveInfinity;
            float surfaceDistance = Mathf.Min(xDistance, yDistance);
            basePoint = (Vector2)slimeBounds.center
                + direction * Mathf.Max(0f, surfaceDistance - Mathf.Clamp(Mathf.Min(half.x, half.y) * 0.08f, 0.08f, 0.24f));
            attackCenter = basePoint + direction * (length * 0.5f);
            attackSize = new Vector2(width, length + 0.16f);
            attackAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f;
        }

        private void HitEnemiesWithSlimeSpike(Vector2 direction)
        {
            GetSlimeSpikeGeometry(direction, out _, out _, out Vector2 center, out Vector2 size, out float angle);
            Collider2D[] hits = Physics2D.OverlapBoxAll(center, size, angle);
            HashSet<StageEnemyCharacter> placedHit = new HashSet<StageEnemyCharacter>();
            HashSet<StageBlockBreakerEnemy> challengeHit = new HashSet<StageBlockBreakerEnemy>();
            HashSet<StageValueCrate> crateHit = new HashSet<StageValueCrate>();
            HashSet<StageBalloonTarget> balloonHit = new HashSet<StageBalloonTarget>();
            HashSet<StageBomb> bombHit = new HashSet<StageBomb>();
            HashSet<CarryableObject> boxHit = new HashSet<CarryableObject>();
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D hit = hits[i];
                if (hit == null || hit.transform.IsChildOf(transform)) continue;
                StageBlockBreakerEnemy challengeEnemy = hit.GetComponentInParent<StageBlockBreakerEnemy>();
                if (challengeEnemy != null)
                {
                    if (challengeHit.Add(challengeEnemy)) challengeEnemy.HitByCatScratch();
                    continue;
                }
                StageEnemyCharacter placedEnemy = hit.GetComponentInParent<StageEnemyCharacter>();
                if (placedEnemy != null && !placedEnemy.IsDefeated && placedHit.Add(placedEnemy))
                {
                    placedEnemy.HitByCatScratch();
                    continue;
                }
                StageValueCrate crate = hit.GetComponentInParent<StageValueCrate>();
                if (crate != null && !crate.IsBroken && crateHit.Add(crate))
                {
                    crate.Hit(hit.ClosestPoint(center), playerController);
                    continue;
                }
                StageBalloonTarget balloon = hit.GetComponentInParent<StageBalloonTarget>();
                if (balloon != null && balloonHit.Add(balloon))
                {
                    balloon.Hit(hit.ClosestPoint(center));
                    continue;
                }
                StageBomb bomb = hit.GetComponentInParent<StageBomb>();
                if (bomb != null && !bomb.HasExploded && bombHit.Add(bomb))
                {
                    bomb.TriggerFromSlimeSpike();
                    continue;
                }
                CarryableObject box = hit.GetComponentInParent<CarryableObject>();
                if (box != null && boxHit.Add(box))
                    stageManager?.RequestSlimeBoxBreak(box.transform, hit.ClosestPoint(center));
            }
        }

        private bool HitPlayersWithSlimeSpike(Vector2 direction, bool localPlayerOnly)
        {
            GetSlimeSpikeGeometry(direction, out _, out _, out Vector2 center, out Vector2 size, out float angle);
            if (stageManager == null) stageManager = FindFirstObjectByType<StageManager>();
            if (stageManager == null) return false;
            // The generated pre-stage rooms are cooperative preparation spaces.
            // A slime spike may still be shown there, but it must never eliminate
            // another participant while everyone is drawing or getting ready.
            if (stageManager.IsChallengeReadyRoomActive) return false;
            Collider2D[] hits = Physics2D.OverlapBoxAll(center, size, angle);
            HashSet<PlayerController2D> players = new HashSet<PlayerController2D>();
            bool hitAny = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D hit = hits[i];
                if (hit == null || hit.transform.IsChildOf(transform)) continue;
                PlayerController2D target = hit.GetComponentInParent<PlayerController2D>();
                if (target == null || target == playerController || !target.gameObject.activeInHierarchy) continue;
                if (!players.Add(target)) continue;
                // A remote spike is simulated on every peer, but only that
                // peer's locally-owned avatars should apply the hazard result.
                // Comparing against ActivePlayerTransform dropped P2-P4 in
                // mixed local/online sessions.
                if (localPlayerOnly && !stageManager.IsLocallyControlledPlayer(target)) continue;
                if (stageManager.IsPlayerEliminated(target) || stageManager.IsPlayerRespawning(target)) continue;
                stageManager.RespawnFromHazard(target);
                hitAny = true;
            }
            return hitAny;
        }

        internal void PlayRemoteSlimeSpikeEffect(Vector2 direction)
        {
            if (!isActiveAndEnabled) return;
            direction = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.up;
            PlaySlimeSpikeEffect(direction, false);
            HitPlayersWithSlimeSpike(direction, true);
        }

        private void PlaySlimeSpikeEffect(Vector2 direction, bool broadcast)
        {
            direction = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.up;
            GetSlimeSpikeGeometry(direction, out _, out Vector2 basePoint, out _, out Vector2 attackSize, out _);
            float slimeInk = abilityController != null ? abilityController.CurrentProfile.SlimeInk : 0f;
            float length = PlayerController2D.CalculateSlimeSpikeLength(slimeInk);
            float width = attackSize.x;
            Color color = bodyBuilder != null
                ? bodyBuilder.PlayerColor
                : new Color(0.62f, 0.22f, 0.9f, 1f);
            GameObject root = new GameObject("Slime Aimed Spike Burst");
            root.transform.SetParent(transform, false);
            activeSlimeSpikeEffects.RemoveAll(effect => effect == null);
            activeSlimeSpikeEffects.Add(root);
            float halfBase = Mathf.Clamp(width * 0.23f, 0.2f, 0.65f);
            Vector2 perpendicular = new Vector2(-direction.y, direction.x);
            Vector3 crown = basePoint;
            Vector3[] finalPoints =
            {
                (Vector3)(basePoint - perpendicular * halfBase),
                (Vector3)(basePoint + direction * (length * 0.9f) - perpendicular * (halfBase * 0.18f)),
                (Vector3)(basePoint + direction * length),
                (Vector3)(basePoint + direction * (length * 0.88f) + perpendicular * (halfBase * 0.16f)),
                (Vector3)(basePoint + perpendicular * halfBase)
            };
            crown = root.transform.InverseTransformPoint(crown);
            for (int i = 0; i < finalPoints.Length; i++)
                finalPoints[i] = root.transform.InverseTransformPoint(finalPoints[i]);
            GameObject spikeObject = new GameObject("Body Color Crayon Spike");
            spikeObject.transform.SetParent(root.transform, false);
            LineRenderer spike = spikeObject.AddComponent<LineRenderer>();
            spike.useWorldSpace = false;
            spike.positionCount = finalPoints.Length;
            spike.numCapVertices = 7;
            spike.numCornerVertices = 5;
            spike.sortingOrder = 250;
            spike.sharedMaterial = GetPreviewMaterial();
            spike.startWidth = 0.11f;
            spike.endWidth = 0.11f;
            spike.startColor = color;
            spike.endColor = color;
            StartCoroutine(AnimateSlimeSpike(root, spike, crown, finalPoints, 0.46f));
            GameSfx.PlayAt(SfxId.SlimeRelease, basePoint, 1.2f);
            if (broadcast) stageManager?.BroadcastLocalAbilityEffect(playerController, "slime_spike", direction);
        }

        private IEnumerator AnimateSlimeSpike(
            GameObject root, LineRenderer spike, Vector3 crown, Vector3[] finalPoints, float duration)
        {
            float elapsed = 0f;
            while (root != null && elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
                float extension;
                if (t < 0.3f)
                {
                    float grow = Mathf.Clamp01(t / 0.3f);
                    extension = 1f - (1f - grow) * (1f - grow);
                }
                else if (t < 0.68f) extension = 1f;
                else
                {
                    float retract = Mathf.InverseLerp(0.68f, 1f, t);
                    extension = 1f - retract * retract;
                }
                if (spike != null)
                    for (int point = 0; point < finalPoints.Length; point++)
                        spike.SetPosition(point, Vector3.Lerp(crown, finalPoints[point], extension));
                yield return null;
            }
            activeSlimeSpikeEffects.Remove(root);
            if (root != null) Destroy(root);
        }

        private void ClearSlimeSpikeEffects()
        {
            for (int i = activeSlimeSpikeEffects.Count - 1; i >= 0; i--)
            {
                GameObject effect = activeSlimeSpikeEffects[i];
                if (effect == null) continue;
                // Disable immediately; Destroy is deferred until the end of the
                // frame and would otherwise leave the extended spike visible for
                // one more rendered frame during the death transition.
                effect.SetActive(false);
                Destroy(effect);
            }
            activeSlimeSpikeEffects.Clear();
        }

        private void PlayCatScratchEffect()
        {
            PlayCatScratchEffect(true);
        }

        internal void PlayRemoteCatScratchEffect()
        {
            PlayCatScratchEffect(false);
        }

        private void PlayCatScratchEffect(bool broadcast)
        {
            Bounds catBounds = new Bounds(transform.position, Vector3.one);
            if (!TryGetSolidBounds(playerController, out catBounds))
            {
                catBounds = new Bounds(transform.position, Vector3.one);
            }
            float facing = GetFacingDirection();
            float frontLegInk = abilityController != null
                ? abilityController.CurrentProfile.CatFrontLegInk
                : 0f;
            float rangeMultiplier = PlayerController2D.CalculateCatScratchRangeMultiplier(frontLegInk);
            Vector3 origin = catBounds.center + Vector3.right * facing * Mathf.Max(0.2f, catBounds.extents.x * 0.45f);
            GameObject root = new GameObject("Cat Scratch Burst");
            root.transform.SetParent(transform, true);
            LineRenderer[] slashes = new LineRenderer[3];
            Color scratchColor = new Color(1f, 0.42f, 0.08f, 1f);
            for (int i = 0; i < slashes.Length; i++)
            {
                GameObject slashObject = new GameObject("Claw Slash " + (i + 1));
                slashObject.transform.SetParent(root.transform, false);
                LineRenderer slash = slashObject.AddComponent<LineRenderer>();
                slash.useWorldSpace = true;
                slash.positionCount = 4;
                slash.numCapVertices = 6;
                slash.numCornerVertices = 5;
                slash.sortingOrder = 245 + i;
                slash.sharedMaterial = GetPreviewMaterial();
                slash.startWidth = 0.11f;
                slash.endWidth = 0.035f;
                slash.startColor = scratchColor;
                slash.endColor = new Color(1f, 0.86f, 0.24f, 0.95f);
                float lane = i - 1f;
                Vector3 forward = Vector3.right * facing;
                slash.SetPosition(0, origin + Vector3.up * (lane * 0.2f - 0.25f));
                slash.SetPosition(1, origin + forward * (0.38f * rangeMultiplier) + Vector3.up * (lane * 0.16f + 0.22f));
                slash.SetPosition(2, origin + forward * (0.82f * rangeMultiplier) + Vector3.up * (lane * 0.09f + 0.34f));
                slash.SetPosition(3, origin + forward * (1.2f * rangeMultiplier) + Vector3.up * (lane * 0.03f + 0.12f));
                slashes[i] = slash;
            }
            GameSfx.PlayAt(SfxId.CatClawAttach, origin, 1.28f);
            Destroy(root, 0.32f);
            StartCoroutine(FadeCatScratch(slashes, 0.28f));
            if (broadcast)
                stageManager?.BroadcastLocalAbilityEffect(playerController, "cat_scratch");
        }

        private static IEnumerator FadeCatScratch(LineRenderer[] slashes, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float alpha = 1f - Mathf.Clamp01(elapsed / duration);
                for (int i = 0; i < slashes.Length; i++)
                {
                    if (slashes[i] == null) continue;
                    Color start = slashes[i].startColor;
                    Color end = slashes[i].endColor;
                    start.a = alpha;
                    end.a = alpha;
                    slashes[i].startColor = start;
                    slashes[i].endColor = end;
                }
                yield return null;
            }
        }

        private static Bounds GetSolidBounds(GameObject target)
        {
            Bounds bounds = new Bounds(target != null ? target.transform.position : Vector3.zero, Vector3.one * 0.5f);
            if (target == null) return bounds;
            Collider2D[] colliders = target.GetComponentsInChildren<Collider2D>(false);
            bool found = false;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || !collider.enabled || collider.isTrigger) continue;
                if (!found)
                {
                    bounds = collider.bounds;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }
            return bounds;
        }

        private void UpdateSlimeAttachmentVisual(PlayerController2D target, bool useAttachedAnchor)
        {
            if (target == null || slimeAttachBridge == null || slimeAttachRing == null)
            {
                SetSlimeAttachmentVisualVisible(false);
                return;
            }
            for (int i = 0; i < catClawLines.Length; i++)
            {
                if (catClawLines[i] != null) catClawLines[i].enabled = false;
            }
            for (int i = 0; i < birdBeakLines.Length; i++)
            {
                if (birdBeakLines[i] != null) birdBeakLines[i].enabled = false;
            }

            Vector3 slimeCenter = transform.position;
            if (TryGetSolidBounds(playerController, out Bounds slimeBounds))
            {
                slimeCenter = slimeBounds.center;
            }

            Vector3 targetCenter = target.transform.position;
            Bounds targetBounds = new Bounds(targetCenter, Vector3.one * 0.5f);
            if (TryGetSolidBounds(target, out Bounds measuredTargetBounds))
            {
                targetBounds = measuredTargetBounds;
                targetCenter = measuredTargetBounds.center;
            }

            Vector3 contact = useAttachedAnchor
                ? target.transform.position + target.transform.TransformVector(slimeAttachLocalOffset) * 0.45f
                : targetBounds.ClosestPoint(slimeCenter);
            if ((contact - targetCenter).sqrMagnitude < 0.01f)
            {
                Vector3 towardSlime = (slimeCenter - targetCenter).normalized;
                contact = targetCenter + towardSlime * 0.25f;
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f);
            Vector3 delta = contact - slimeCenter;
            Vector3 perpendicular = delta.sqrMagnitude > 0.001f
                ? new Vector3(-delta.y, delta.x, 0f).normalized
                : Vector3.up;
            Vector3 middle = Vector3.Lerp(slimeCenter, contact, 0.55f)
                + perpendicular * Mathf.Lerp(-0.035f, 0.055f, pulse);
            Color gooColor = bodyBuilder != null
                ? Color.Lerp(bodyBuilder.PlayerColor, new Color(0.2f, 1f, 0.55f, 1f), 0.42f)
                : new Color(0.2f, 1f, 0.55f, 1f);
            gooColor.a = 0.82f;

            slimeAttachBridge.enabled = true;
            slimeAttachBridge.startWidth = Mathf.Lerp(0.13f, 0.2f, pulse);
            slimeAttachBridge.endWidth = Mathf.Lerp(0.2f, 0.27f, pulse);
            slimeAttachBridge.startColor = gooColor;
            slimeAttachBridge.endColor = gooColor;
            slimeAttachBridge.SetPosition(0, slimeCenter);
            slimeAttachBridge.SetPosition(1, middle);
            slimeAttachBridge.SetPosition(2, contact);

            slimeAttachRing.enabled = true;
            slimeAttachRing.startWidth = 0.055f;
            slimeAttachRing.endWidth = 0.055f;
            slimeAttachRing.startColor = gooColor;
            slimeAttachRing.endColor = gooColor;
            float radius = Mathf.Lerp(0.22f, 0.3f, pulse);
            for (int i = 0; i < slimeAttachRing.positionCount; i++)
            {
                float angle = i / (float)slimeAttachRing.positionCount * Mathf.PI * 2f;
                float wobble = 1f + Mathf.Sin(angle * 3f + Time.unscaledTime * 6f) * 0.09f;
                slimeAttachRing.SetPosition(
                    i,
                    contact + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius * wobble);
            }
        }

        private void SetSlimeAttachmentVisualVisible(bool visible)
        {
            if (slimeAttachBridge != null)
            {
                slimeAttachBridge.enabled = visible;
            }
            if (slimeAttachRing != null)
            {
                slimeAttachRing.enabled = visible;
            }
            if (!visible)
            {
                for (int i = 0; i < catClawLines.Length; i++)
                {
                    if (catClawLines[i] != null) catClawLines[i].enabled = false;
                }
                for (int i = 0; i < birdBeakLines.Length; i++)
                {
                    if (birdBeakLines[i] != null) birdBeakLines[i].enabled = false;
                }
            }
        }

        private bool TryGetSolidBounds(PlayerController2D controller, out Bounds bounds)
        {
            bounds = controller != null
                ? new Bounds(controller.transform.position, Vector3.zero)
                : new Bounds(Vector3.zero, Vector3.zero);
            if (controller == null)
            {
                return false;
            }

            if (controller == slimeAttachedPlayer
                && friendCarryProxy != null
                && friendCarryProxy.enabled)
            {
                bounds = friendCarryProxy.bounds;
                return true;
            }
            if (controller == heldPlayerController
                && heldPlayerCarryProxy != null
                && heldPlayerCarryProxy.enabled)
            {
                bounds = heldPlayerCarryProxy.bounds;
                return true;
            }
            if (controller == playerController
                && slimeAttachedPlayer != null
                && hasFriendCarrierBoundsCache)
            {
                Vector3 scale = transform.lossyScale;
                bounds = new Bounds(
                    transform.TransformPoint(friendCarrierBoundsLocalCenter),
                    new Vector3(
                        friendCarrierBoundsLocalSize.x * Mathf.Abs(scale.x),
                        friendCarrierBoundsLocalSize.y * Mathf.Abs(scale.y),
                        friendCarrierBoundsLocalSize.z));
                return true;
            }

            bool hasBounds = false;
            Collider2D[] colliders = controller.GetComponentsInChildren<Collider2D>(false);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                bool isActiveCarryProxy = collider == heldPlayerCarryProxy
                    || collider == friendCarryProxy;
                if (collider == null || !collider.enabled
                    || (collider.isTrigger && !isActiveCarryProxy))
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = collider.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            return hasBounds;
        }

        private LineRenderer CreatePreviewLine(string name, Transform parent, float width)
        {
            GameObject lineObject = new GameObject(name);
            lineObject.transform.SetParent(parent, false);

            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.numCapVertices = 6;
            line.numCornerVertices = 4;
            line.sortingOrder = 240;
            line.startWidth = width;
            line.endWidth = width;
            line.material = GetPreviewMaterial();
            Color previewColor = new Color(1f, 0.82f, 0.08f, 0.96f);
            line.startColor = previewColor;
            line.endColor = previewColor;
            return line;
        }

        private void UpdateThrowPreview(Vector3 anchor)
        {
            if (throwPreviewLine == null)
            {
                return;
            }

            SetThrowPreviewVisible(true);

            Vector2 direction = GetThrowDirection();
            displayedThrowDirection = direction;
            hasDisplayedThrowDirection = true;
            Vector3 start = anchor + Vector3.up * 0.1f;
            float previewScale = Mathf.Clamp(GetCurrentThrowSpeed() / Mathf.Max(throwSpeed, 0.1f), 1f, 1.5f);
            Vector3 end = start + (Vector3)(direction * throwPreviewLength * previewScale);
            Vector2 perpendicular = new Vector2(-direction.y, direction.x);
            Vector3 headBase = end - (Vector3)(direction * 0.32f);
            Vector3 headA = headBase + (Vector3)(perpendicular * 0.16f);
            Vector3 headB = headBase - (Vector3)(perpendicular * 0.16f);

            SetLine(throwPreviewLine, start, end);
            SetLine(throwPreviewHeadA, end, headA);
            SetLine(throwPreviewHeadB, end, headB);
        }

        private void SetThrowPreviewVisible(bool visible)
        {
            if (throwPreviewLine != null)
            {
                throwPreviewLine.enabled = visible;
            }

            if (throwPreviewHeadA != null)
            {
                throwPreviewHeadA.enabled = visible;
            }

            if (throwPreviewHeadB != null)
            {
                throwPreviewHeadB.enabled = visible;
            }
        }

        private static void SetLine(LineRenderer line, Vector3 start, Vector3 end)
        {
            if (line == null)
            {
                return;
            }

            line.SetPosition(0, start);
            line.SetPosition(1, end);
        }

        private Material GetPreviewMaterial()
        {
            if (previewMaterial != null)
            {
                return previewMaterial;
            }

            previewMaterial = DoodleRuntimeAssets.LineMaterial;
            return previewMaterial;
        }

        private float GetCurrentThrowSpeed()
        {
            float armInk = abilityController != null ? abilityController.CurrentProfile.ArmInk : 0f;
            float inkMultiplier = 1f + Mathf.Clamp(armInk * armInkThrowScale, 0f, 2.5f);
            float targetMultiplier = heldPlayerController != null ? heldPlayerThrowMultiplier : 1f;
            return throwSpeed * inkMultiplier * targetMultiplier;
        }

        private static Collider2D CreateCarryProxy(
            PlayerController2D target,
            IList<Collider2D> sourceColliders,
            List<Collider2D> recordedColliders,
            List<bool> recordedEnabledStates,
            List<bool> recordedTriggerStates,
            bool forceProxy = false,
            bool disableOriginals = true)
        {
            recordedColliders?.Clear();
            recordedEnabledStates?.Clear();
            recordedTriggerStates?.Clear();
            if (target == null || sourceColliders == null)
            {
                return null;
            }

            int solidCount = 0;
            Bounds bounds = default;
            bool hasBounds = false;
            for (int i = 0; i < sourceColliders.Count; i++)
            {
                Collider2D current = sourceColliders[i];
                if (current == null || !current.enabled || current.isTrigger)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = current.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(current.bounds);
                }
                solidCount++;
            }

            if (!hasBounds || (!forceProxy && solidCount <= CarryProxyColliderThreshold))
            {
                return null;
            }

            CapsuleCollider2D proxy = target.gameObject.AddComponent<CapsuleCollider2D>();
            proxy.usedByEffector = false;
            // Positioning while held is resolved by the explicit casts below.
            // A trigger proxy cannot be solved through a ceiling by the physics
            // engine, which prevents the carried pair from being launched.
            proxy.isTrigger = true;
            Vector3 scale = target.transform.lossyScale;
            float scaleX = Mathf.Max(0.0001f, Mathf.Abs(scale.x));
            float scaleY = Mathf.Max(0.0001f, Mathf.Abs(scale.y));
            Vector3 localCenter = target.transform.InverseTransformPoint(bounds.center);
            proxy.offset = new Vector2(localCenter.x, localCenter.y);
            proxy.size = new Vector2(
                Mathf.Max(0.18f, bounds.size.x / scaleX),
                Mathf.Max(0.18f, bounds.size.y / scaleY));
            proxy.direction = proxy.size.y >= proxy.size.x
                ? CapsuleDirection2D.Vertical
                : CapsuleDirection2D.Horizontal;

            if (recordedColliders != null
                && recordedEnabledStates != null
                && recordedTriggerStates != null)
            {
                for (int i = 0; i < sourceColliders.Count; i++)
                {
                    Collider2D current = sourceColliders[i];
                    if (current == null)
                    {
                        continue;
                    }
                    recordedColliders.Add(current);
                    recordedEnabledStates.Add(current.enabled);
                    recordedTriggerStates.Add(current.isTrigger);
                    if (disableOriginals && !current.isTrigger)
                    {
                        current.enabled = false;
                    }
                }
            }

            return proxy;
        }

        private IEnumerator RestoreCarryProxy(
            Collider2D proxy,
            Collider2D[] originalColliders,
            bool[] originalEnabledStates,
            bool[] originalTriggerStates,
            Collider2D[] carrierColliders)
        {
            float restoreDeadline = Time.time + Mathf.Min(0.16f, postThrowCollisionRestoreTimeout);
            Collider2D[] proxyArray = proxy != null ? new[] { proxy } : new Collider2D[0];
            while (proxy != null
                && Time.time < restoreDeadline
                && AnyCollidersOverlap(proxyArray, carrierColliders))
            {
                yield return new WaitForFixedUpdate();
            }

            RestoreCarryProxyImmediately(
                proxy,
                originalColliders,
                originalEnabledStates,
                originalTriggerStates,
                carrierColliders);
        }

        private void RestoreCarryProxySafely(
            Collider2D proxy,
            Collider2D[] originalColliders,
            bool[] originalEnabledStates,
            bool[] originalTriggerStates,
            Collider2D[] carrierColliders,
            bool refreshOnlineCollisionSafety = true)
        {
            // Never leave a released player with only the trigger proxy for even
            // one physics step. A falling release could cross a thin floor before
            // the delayed restore coroutine ran, leaving every real foot collider
            // below the stage. The lifted carry pose already separates the pair,
            // so restore the original drawing in this same frame.
            RestoreCarryProxyImmediately(
                proxy,
                originalColliders,
                originalEnabledStates,
                originalTriggerStates,
                carrierColliders,
                refreshOnlineCollisionSafety);
        }

        private void RestoreCarryProxyImmediately(
            Collider2D proxy,
            Collider2D[] originalColliders,
            bool[] originalEnabledStates,
            bool[] originalTriggerStates,
            Collider2D[] carrierColliders,
            bool refreshOnlineCollisionSafety = true)
        {
            if (proxy != null)
            {
                if (!proxy.isTrigger)
                {
                    SetCollisionIgnored(new[] { proxy }, carrierColliders, false);
                }
                proxy.enabled = false;
                Destroy(proxy);
            }

            for (int i = 0; i < originalColliders.Length; i++)
            {
                Collider2D current = originalColliders[i];
                if (current == null)
                {
                    continue;
                }
                if (i < originalTriggerStates.Length)
                {
                    current.isTrigger = originalTriggerStates[i];
                }
                current.enabled = i < originalEnabledStates.Length
                    ? originalEnabledStates[i]
                    : true;
            }
            if (refreshOnlineCollisionSafety)
            {
                stageManager?.RefreshOnlinePlayerCollisionSafety();
            }
        }

        private IEnumerator RestoreReleasedCollisions(
            Collider2D[] releasedColliders,
            Collider2D[] carrierColliders,
            bool refreshOnlineCollisionSafety)
        {
            float minimumRestoreAt = Time.time + postThrowCollisionIgnoreTime;
            float restoreDeadline = Time.time + Mathf.Max(postThrowCollisionIgnoreTime, postThrowCollisionRestoreTimeout);
            var waitForPhysics = new WaitForFixedUpdate();
            while (Time.time < minimumRestoreAt)
            {
                yield return waitForPhysics;
            }
            var carrierBounds = new Bounds[carrierColliders.Length];
            while (Time.time < restoreDeadline && AnyCollidersOverlap(releasedColliders, carrierColliders, carrierBounds))
            {
                yield return waitForPhysics;
            }

            SetCollisionIgnored(releasedColliders, carrierColliders, false);
            if (refreshOnlineCollisionSafety)
            {
                stageManager?.RefreshOnlinePlayerCollisionSafety();
            }
        }

        private void RestoreReleasedCollisionsSafely(
            Collider2D[] releasedColliders,
            Collider2D[] carrierColliders,
            bool refreshOnlineCollisionSafety = false)
        {
            if (isActiveAndEnabled && gameObject.activeInHierarchy)
            {
                StartCoroutine(RestoreReleasedCollisions(
                    releasedColliders,
                    carrierColliders,
                    refreshOnlineCollisionSafety));
                return;
            }

            // A disabled/inactive player cannot host a coroutine. Its colliders
            // are not participating in physics, so immediate restoration is safe
            // and prevents the ignore state leaking into the next retry.
            SetCollisionIgnored(releasedColliders, carrierColliders, false);
            if (refreshOnlineCollisionSafety)
            {
                stageManager?.RefreshOnlinePlayerCollisionSafety();
            }
        }

        private static bool AnyCollidersOverlap(Collider2D[] first, Collider2D[] second, Bounds[] secondBounds = null)
        {
            secondBounds ??= new Bounds[second.Length];
            Bounds combined = default;
            bool hasBounds = false;
            for (int j = 0; j < second.Length; j++)
            {
                Collider2D collider = second[j];
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                Bounds bounds = collider.bounds;
                secondBounds[j] = bounds;
                if (hasBounds) combined.Encapsulate(bounds);
                else { combined = bounds; hasBounds = true; }
            }
            if (!hasBounds) return false;

            for (int i = 0; i < first.Length; i++)
            {
                Collider2D a = first[i];
                if (a == null || !a.enabled || !a.gameObject.activeInHierarchy)
                {
                    continue;
                }
                Bounds firstBounds = a.bounds;
                if (!BoundsOverlap2D(firstBounds, combined)) continue;

                for (int j = 0; j < second.Length; j++)
                {
                    Collider2D b = second[j];
                    if (!BoundsOverlap2D(firstBounds, secondBounds[j]) || b == null || a == b
                        || !b.enabled || !b.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    if (a.Distance(b).isOverlapped)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool BoundsOverlap2D(Bounds first, Bounds second)
        {
            Vector3 firstMin = first.min, firstMax = first.max;
            Vector3 secondMin = second.min, secondMax = second.max;
            return firstMin.x <= secondMax.x && firstMax.x >= secondMin.x
                && firstMin.y <= secondMax.y && firstMax.y >= secondMin.y;
        }

        private void RefreshHeldPlayerCollisionIgnores()
        {
            if (heldPlayerController == null || heldTransform == null)
            {
                return;
            }

            heldPlayerColliderScratch.Clear();
            carrierColliderScratch.Clear();
            heldTransform.GetComponentsInChildren(true, heldPlayerColliderScratch);
            GetComponentsInChildren(true, carrierColliderScratch);

            if (heldPlayerCarryProxy != null)
            {
                for (int i = 0; i < heldPlayerColliderScratch.Count; i++)
                {
                    Collider2D current = heldPlayerColliderScratch[i];
                    if (current == null
                        || current == heldPlayerCarryProxy
                        || heldColliderSet.Contains(current))
                    {
                        continue;
                    }

                    heldColliderSet.Add(current);
                    heldColliders.Add(current);
                    heldColliderEnabledStates.Add(current.enabled);
                    heldColliderTriggerStates.Add(current.isTrigger);
                    if (!current.isTrigger)
                    {
                        current.enabled = false;
                    }
                }

                for (int i = 0; i < carrierColliderScratch.Count; i++)
                {
                    Collider2D current = carrierColliderScratch[i];
                    if (current != null)
                    {
                        heldCarrierColliderSet.Add(current);
                    }
                }
                return;
            }

            for (int i = 0; i < heldPlayerColliderScratch.Count; i++)
            {
                Collider2D current = heldPlayerColliderScratch[i];
                if (current == null || heldColliderSet.Contains(current))
                {
                    continue;
                }

                // Online redraw and character rebuild can replace all segment
                // colliders without replacing the player root. Remember every
                // replacement so release restores it and never lets it push the
                // carrier from inside during the hold.
                heldColliderSet.Add(current);
                heldColliders.Add(current);
                heldColliderEnabledStates.Add(current.enabled);
                heldColliderTriggerStates.Add(current.isTrigger);
                current.enabled = true;

                // Existing pairs were ignored once when pickup started. A filled
                // drawing can have hundreds of segment colliders, so repeating
                // every pair every frame causes an O(n*m) physics spike. Only a
                // collider created by a redraw/body rebuild needs new pairs.
                for (int carrierIndex = 0; carrierIndex < carrierColliderScratch.Count; carrierIndex++)
                {
                    Collider2D carrierCollider = carrierColliderScratch[carrierIndex];
                    if (carrierCollider != null && carrierCollider != current)
                    {
                        Physics2D.IgnoreCollision(current, carrierCollider, true);
                    }
                }
            }

            for (int i = 0; i < carrierColliderScratch.Count; i++)
            {
                Collider2D current = carrierColliderScratch[i];
                if (current == null || !heldCarrierColliderSet.Add(current))
                {
                    continue;
                }

                for (int heldIndex = 0; heldIndex < heldPlayerColliderScratch.Count; heldIndex++)
                {
                    Collider2D heldCollider = heldPlayerColliderScratch[heldIndex];
                    if (heldCollider != null && heldCollider != current)
                    {
                        Physics2D.IgnoreCollision(current, heldCollider, true);
                    }
                }
            }
        }

        private void RefreshFriendAttachmentCollisionIgnores()
        {
            if (slimeAttachedPlayer == null || !slimeAttachedAsFriendCarrier) return;

            heldPlayerColliderScratch.Clear();
            carrierColliderScratch.Clear();
            slimeAttachedPlayer.GetComponentsInChildren(true, heldPlayerColliderScratch);
            GetComponentsInChildren(true, carrierColliderScratch);

            if (friendCarryProxy != null)
            {
                for (int i = 0; i < heldPlayerColliderScratch.Count; i++)
                {
                    Collider2D current = heldPlayerColliderScratch[i];
                    if (current == null
                        || current == friendCarryProxy
                        || friendCarryOriginalColliderSet.Contains(current))
                    {
                        continue;
                    }
                    friendCarryOriginalColliders.Add(current);
                    friendCarryOriginalColliderSet.Add(current);
                    friendCarryOriginalEnabledStates.Add(current.enabled);
                    friendCarryOriginalTriggerStates.Add(current.isTrigger);
                    if (!current.isTrigger)
                    {
                        current.enabled = false;
                    }
                }

                if (!ColliderListMatchesArray(carrierColliderScratch, slimeOwnColliders))
                {
                    slimeOwnColliders = carrierColliderScratch.ToArray();
                }
                slimeTargetColliders = new[] { friendCarryProxy };
                return;
            }

            if (ColliderListMatchesArray(carrierColliderScratch, slimeOwnColliders)
                && ColliderListMatchesArray(heldPlayerColliderScratch, slimeTargetColliders))
            {
                return;
            }

            // Online redraw and species changes can replace a player's many
            // segment colliders without replacing the player root. Ignore every
            // replacement before the next physics simulation so a carried body
            // cannot launch its cat/bird carrier from inside on a slope.
            SetCollisionIgnored(carrierColliderScratch, heldPlayerColliderScratch, true);
            slimeOwnColliders = carrierColliderScratch.ToArray();
            slimeTargetColliders = heldPlayerColliderScratch.ToArray();
        }

        private static bool ColliderListMatchesArray(IList<Collider2D> current, Collider2D[] previous)
        {
            if (previous == null || current.Count != previous.Length) return false;
            for (int i = 0; i < current.Count; i++)
            {
                // GetComponentsInChildren returns hierarchy order consistently.
                // Comparing the same slots keeps this check linear for dense
                // drawings instead of scanning the full previous array per item.
                if (current[i] != previous[i]) return false;
            }
            return true;
        }

        private static void SetCollisionIgnored(
            IList<Collider2D> first,
            IList<Collider2D> second,
            bool ignored)
        {
            for (int i = 0; i < first.Count; i++)
            {
                Collider2D a = first[i];
                if (a == null)
                {
                    continue;
                }

                for (int j = 0; j < second.Count; j++)
                {
                    Collider2D b = second[j];
                    if (b != null && a != b)
                    {
                        Physics2D.IgnoreCollision(a, b, ignored);
                    }
                }
            }
        }

        private string GetHeldOnlinePlayerId(PlayerController2D heldPlayer)
        {
            if (onlineManager == null || stageManager == null || heldPlayer == null)
            {
                return null;
            }

            if (onlineManager.State != OnlineConnectionState.InLobby && onlineManager.State != OnlineConnectionState.Playing)
            {
                return null;
            }

            return stageManager.GetOnlinePlayerId(heldPlayer);
        }

        private bool IsRemoteOnlineReplica()
        {
            if (onlineManager == null
                || stageManager == null
                || playerController == null
                || (onlineManager.State != OnlineConnectionState.InLobby
                    && onlineManager.State != OnlineConnectionState.Matching
                    && onlineManager.State != OnlineConnectionState.Playing))
            {
                return false;
            }

            // Every avatar owned by this machine is local. During lobby/body
            // resynchronisation the id dictionaries can be rebuilt one frame
            // before the EOS local id settles; never let that transient state
            // make P2-P4 ignore their own carry input.
            if (stageManager.IsLocallyControlledPlayer(playerController))
            {
                return false;
            }

            string playerId = stageManager.GetOnlinePlayerId(playerController);
            return !string.IsNullOrEmpty(playerId)
                && !OnlinePlayerIdentity.IsOwnedByConnection(playerId, onlineManager.LocalPlayerId);
        }

        private void SendCarryEvent(string action, Vector2 releaseVelocity)
        {
            if (onlineManager == null || string.IsNullOrEmpty(heldOnlinePlayerId))
            {
                return;
            }

            onlineManager.SendCarryData(new OnlineCarryData
            {
                CarrierPlayerId = stageManager != null ? stageManager.GetOnlinePlayerId(playerController) : null,
                TargetPlayerId = heldOnlinePlayerId,
                Action = action,
                ReleaseVelocity = releaseVelocity,
                ReleasePosition = heldTransform != null ? (Vector2)heldTransform.position : (Vector2)transform.position,
                EventSequence = ++nextCarryEventSequence
            });
        }

        private void SendFriendAttachEvent(string action, string targetPlayerId, Vector2 releaseVelocity)
        {
            if (onlineManager == null || string.IsNullOrEmpty(targetPlayerId)) return;
            onlineManager.SendCarryData(new OnlineCarryData
            {
                CarrierPlayerId = stageManager != null ? stageManager.GetOnlinePlayerId(playerController) : null,
                TargetPlayerId = targetPlayerId,
                Action = action,
                ReleaseVelocity = releaseVelocity,
                ReleasePosition = slimeAttachedPlayer != null
                    ? (Vector2)slimeAttachedPlayer.transform.position
                    : (Vector2)transform.position,
                LocalOffset = slimeAttachLocalOffset,
                EventSequence = ++nextCarryEventSequence
            });
        }

        private StageGimmickSyncManager ResolveGimmickSyncManager()
        {
            if (gimmickSyncManager == null)
            {
                gimmickSyncManager = FindFirstObjectByType<StageGimmickSyncManager>();
            }

            return gimmickSyncManager;
        }
    }
}
