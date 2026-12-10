using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed class JumpPad : MonoBehaviour
    {
        [SerializeField] private float jumpVelocity = 27f;
        [SerializeField] private float targetJumpHeight;
        [SerializeField] private Transform animatedRoot;
        [SerializeField] private float birdLaunchMultiplier = 3f;
        private float ceilingLimitY = float.PositiveInfinity;
        private float ceilingClearance = 0.3f;

        private Vector3 animatedOrigin;
        private float bounceTimer;
        public int VisualLaunchSequence { get; private set; }

        public void Configure(Transform visualRoot, float launchVelocity)
        {
            animatedRoot = visualRoot;
            jumpVelocity = Mathf.Clamp(launchVelocity, 5f, 120f);
            if (animatedRoot != null)
            {
                animatedOrigin = animatedRoot.localPosition;
            }
        }

        public void ConfigureBirdMultiplier(float multiplier)
        {
            birdLaunchMultiplier = Mathf.Clamp(multiplier, 0.25f, 3f);
        }

        public void ConfigureTargetHeight(float height)
        {
            targetJumpHeight = Mathf.Max(0f, height);
        }

        public void ConfigureCeilingLimit(float ceilingY, float clearance)
        {
            ceilingLimitY = ceilingY;
            ceilingClearance = Mathf.Max(0.1f, clearance);
        }

        private void Update()
        {
            if (animatedRoot == null)
            {
                return;
            }

            if (bounceTimer > 0f)
            {
                bounceTimer = Mathf.Max(0f, bounceTimer - Time.deltaTime);
                float t = 1f - bounceTimer / 0.22f;
                float squash = Mathf.Sin(t * Mathf.PI);
                animatedRoot.localPosition = animatedOrigin + Vector3.down * (0.1f * squash);
                return;
            }

            animatedRoot.localPosition = Vector3.Lerp(animatedRoot.localPosition, animatedOrigin, Time.deltaTime * 18f);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            Rigidbody2D rb = other.attachedRigidbody;
            if (rb == null)
            {
                rb = other.GetComponentInParent<Rigidbody2D>();
            }

            if (rb == null)
            {
                return;
            }

            PlayerController2D player = rb.GetComponent<PlayerController2D>();
            bool resolvedCarryChain = false;
            if (player == null) player = other.GetComponentInParent<PlayerController2D>();
            if (player != null && !player.ControlsEnabled && !player.IsFriendCarried)
            {
                // Remote replicas and ready-room players are positioned by their
                // owner/controller. Never launch them or emit one sound per body
                // segment while they overlap a pad.
                return;
            }
            if (player == null && rb.bodyType != RigidbodyType2D.Dynamic)
            {
                // A held weapon can hang below its owner and be the first member
                // of a bird -> player -> gun chain to touch the pad. Follow the
                // weapon back to its holder before resolving the outer carrier.
                PlayerCarryController weaponHolder = rb.GetComponent<StageGun>()?.Holder;
                if (weaponHolder == null)
                    weaponHolder = rb.GetComponent<StageBazooka>()?.Holder;
                if (weaponHolder == null)
                {
                    StageGimmickSyncManager sync = rb.GetComponentInParent<StageGimmickSyncManager>();
                    StageManager manager = Object.FindFirstObjectByType<StageManager>();
                    if (sync != null && manager != null
                        && sync.TryGetObjectOwnerPlayerId(rb.transform, out string ownerId))
                    {
                        weaponHolder = manager.GetOnlinePlayerController(ownerId)
                            ?.GetComponent<PlayerCarryController>();
                    }
                }
                if (weaponHolder != null)
                {
                    player = weaponHolder.GetComponent<PlayerController2D>();
                    rb = weaponHolder.GetComponent<Rigidbody2D>();
                }
            }
            if (player != null && (player.IsFriendCarried || rb == null
                || rb.bodyType != RigidbodyType2D.Dynamic))
            {
                ResolveCarrierLaunchTarget(player.transform, out rb, out player);
                resolvedCarryChain = rb != null;
            }

            // Held guns and carried players use kinematic bodies that are moved by
            // their carrier every LateUpdate. Launching those bodies creates a
            // second, conflicting velocity and can throw the whole carry chain in
            // an unrelated direction when the carrier reaches the pad.
            if (rb == null || rb.bodyType != RigidbodyType2D.Dynamic)
            {
                return;
            }

            float speciesMultiplier = player != null
                && player.CurrentSpecies == DrawManager.Species.Bird
                    ? birdLaunchMultiplier
                    : 1f;
            float launchVelocity = jumpVelocity;
            float gravity = Mathf.Abs(Physics2D.gravity.y * rb.gravityScale);
            if (targetJumpHeight > 0f)
            {
                if (gravity > 0.01f)
                    launchVelocity = Mathf.Sqrt(2f * gravity * targetJumpHeight);

                // A target-height pad is intended to reach one authored tier
                // regardless of species. Applying the bird bonus here would
                // skip multiple tiers and defeat that layout.
                speciesMultiplier = 1f;
            }
            Vector2 launchDirection = transform.up;
            if (launchDirection.sqrMagnitude < 0.001f) launchDirection = Vector2.up;
            launchDirection.Normalize();
            Vector2 velocity = rb.linearVelocity;
            PlayerCarryController launchCarry = player != null
                ? player.GetComponent<PlayerCarryController>()
                : null;
            if (resolvedCarryChain || launchCarry != null && launchCarry.IsCarryingFriend)
            {
                // Bird -> player -> held item can touch the pad through several
                // kinematic colliders in one physics step. Keep the launch rooted
                // in the bird and discard large sideways collision impulses.
                Vector2 tangent = new Vector2(-launchDirection.y, launchDirection.x);
                float tangentSpeed = Mathf.Clamp(Vector2.Dot(velocity, tangent) * 0.2f, -4f, 4f);
                velocity = tangent * tangentSpeed + launchDirection * Vector2.Dot(velocity, launchDirection);
            }
            float currentLaunchSpeed = Vector2.Dot(velocity, launchDirection);
            float targetLaunchSpeed = launchVelocity * speciesMultiplier;
            bool ceilingLimited = false;
            if (!float.IsInfinity(ceilingLimitY)
                && launchDirection.y > 0.001f
                && gravity > 0.01f
                && launchCarry != null
                && launchCarry.TryGetCurrentPlayerTopOffset(out float topOffset))
            {
                // Cap the ballistic apex using the actual authored character
                // bounds. This keeps a bird and its carried teammate just below
                // an enclosed stage ceiling even when their drawings are tall.
                float currentTop = rb.position.y + topOffset;
                float availableRise = ceilingLimitY - ceilingClearance - currentTop;
                float safeVerticalSpeed = availableRise > 0f
                    ? Mathf.Sqrt(2f * gravity * availableRise)
                    : 0f;
                ceilingLimited = safeVerticalSpeed / launchDirection.y < targetLaunchSpeed;
                targetLaunchSpeed = Mathf.Min(
                    targetLaunchSpeed,
                    safeVerticalSpeed / launchDirection.y);
            }
            if (currentLaunchSpeed < targetLaunchSpeed
                || ceilingLimited && currentLaunchSpeed > targetLaunchSpeed)
                velocity += launchDirection * (targetLaunchSpeed - currentLaunchSpeed);
            rb.linearVelocity = velocity;
#if NICO_DRAW_AI_TEST
            if (player != null && velocity.magnitude > 120f)
                Debug.Log($"[PICO PAD LAUNCH] player={player.name} species={player.CurrentSpecies} position={rb.position} velocity={velocity} target={targetLaunchSpeed:F1}");
#endif
            if (launchCarry != null && launchCarry.IsCarryingFriend)
            {
                launchCarry.AuthorizeFriendCarrierUpwardSpeed(
                    Mathf.Max(0f, launchDirection.y * targetLaunchSpeed));
            }
            bounceTimer = 0.22f;
            VisualLaunchSequence++;
            GameSfx.PlayAt(SfxId.JumpPadLaunch, transform.position, speciesMultiplier > 1f ? 1.15f : 1f);
        }

        private static void ResolveCarrierLaunchTarget(
            Transform carriedTarget,
            out Rigidbody2D carrierBody,
            out PlayerController2D carrierPlayer)
        {
            carrierBody = null;
            carrierPlayer = null;
            if (carriedTarget == null) return;

            PlayerCarryController[] carriers = Object.FindObjectsByType<PlayerCarryController>(
                FindObjectsSortMode.None);
            for (int i = 0; i < carriers.Length; i++)
            {
                PlayerCarryController carrier = carriers[i];
                if (carrier == null || !carrier.IsDraggingFriend(carriedTarget)) continue;
                Rigidbody2D body = carrier.GetComponent<Rigidbody2D>();
                if (body == null || body.bodyType != RigidbodyType2D.Dynamic) continue;
                carrierBody = body;
                carrierPlayer = carrier.GetComponent<PlayerController2D>();
                return;
            }
        }
    }
}
