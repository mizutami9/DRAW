#if NICO_DRAW_STEAM && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
using System;
using Steamworks;
using UnityEngine;

namespace DrawBody.Prototype
{
    /// <summary>
    /// Owns the Steamworks client lifetime and exposes read-only authentication
    /// tickets to EOS Connect. Gameplay continues to use the normal EOS network path.
    /// </summary>
    internal sealed class SteamPlatformAuth : MonoBehaviour
    {
#if NICO_DRAW_PLAYTEST
        // Private Steam Playtest app used for final multiplayer verification.
        internal const uint AppId = SteamDistributionIds.PlaytestAppId;
#elif NICO_DRAW_DEMO || NICO_DRAW_STEAM_DEMO_APP
        // Public Steam demo app. Both the filtered public demo and the
        // full-content internal test build initialize against this app.
        internal const uint AppId = SteamDistributionIds.DemoAppId;
#else
        // Paid full-product Steam build.
        internal const uint AppId = SteamDistributionIds.ProductAppId;
#endif
        private const string EosTicketAudience = "epiconlineservices";

        private static SteamPlatformAuth instance;
        private HAuthTicket activeTicket = HAuthTicket.Invalid;
        private Callback<GetTicketForWebApiResponse_t> ticketResponse;
        private Action<bool, string, string> pendingTicket;
        private float ticketDeadline;
        private bool initialized;

        internal static bool IsAvailable => instance != null && instance.initialized;
        internal static string SteamId => IsAvailable ? SteamUser.GetSteamID().ToString() : string.Empty;

        internal static bool TryGetCurrentGameLanguage(out string language)
        {
            language = string.Empty;
            if (!IsAvailable) return false;
            try
            {
                language = SteamApps.GetCurrentGameLanguage();
                return !string.IsNullOrWhiteSpace(language);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[NICO DRAW Steam] Could not read the game language: " + exception.Message);
                language = string.Empty;
                return false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (instance != null) return;
            GameObject owner = new GameObject("SteamPlatformAuth");
            DontDestroyOnLoad(owner);
            instance = owner.AddComponent<SteamPlatformAuth>();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;

#if !UNITY_EDITOR
            if (SteamAPI.RestartAppIfNecessary(new AppId_t(AppId)))
            {
                Debug.Log("[NICO DRAW Steam] Relaunching through the Steam client.");
                Application.Quit();
                return;
            }
#endif

            try
            {
                initialized = SteamAPI.Init();
                if (!initialized)
                {
                    Debug.LogError("[NICO DRAW Steam] SteamAPI.Init failed. Start Steam and launch NICO DRAW from its Library.");
                    return;
                }

                ticketResponse = Callback<GetTicketForWebApiResponse_t>.Create(OnEosTicketReady);
                Debug.Log("[NICO DRAW Steam] Steam initialized for App ID " + AppId + ", user " + SteamId + ".");
            }
            catch (Exception ex)
            {
                initialized = false;
                Debug.LogError("[NICO DRAW Steam] Initialization failed: " + ex.Message);
            }
        }

        private void Update()
        {
            if (!initialized) return;
            SteamAPI.RunCallbacks();
            if (pendingTicket != null && Time.unscaledTime >= ticketDeadline)
                FailTicket("Steam authentication ticket request timed out.");
            SteamAchievements.Tick();
        }

        internal static void RequestEosTicket(Action<bool, string, string> completed)
        {
            if (!IsAvailable)
            {
                completed?.Invoke(false, null, "Steam is not initialized.");
                return;
            }
            instance.BeginTicketRequest(completed);
        }

        private void BeginTicketRequest(Action<bool, string, string> completed)
        {
            if (pendingTicket != null)
            {
                completed?.Invoke(false, null, "Steam authentication ticket request is already pending.");
                return;
            }
            CancelTicket();
            pendingTicket = completed;
            ticketDeadline = Time.unscaledTime + 15f;
            // EOS SteamSessionTicket consumes a Web API ticket, not the P2P
            // GetAuthSessionTicket format. Its audience matches the EOS provider.
            // The token is usable only after Steam delivers the matching callback.
            activeTicket = SteamUser.GetAuthTicketForWebApi(EosTicketAudience);
            if (activeTicket == HAuthTicket.Invalid)
                FailTicket("Steam did not create an EOS session ticket.");
        }

        private void OnEosTicketReady(GetTicketForWebApiResponse_t response)
        {
            if (pendingTicket == null || response.m_hAuthTicket != activeTicket) return;
            if (response.m_eResult != EResult.k_EResultOK)
            {
                FailTicket(response.m_eResult.ToString());
                return;
            }
            int length = checked((int)response.m_cubTicket);
            if (response.m_rgubTicket == null || length <= 0 || length > response.m_rgubTicket.Length)
            {
                FailTicket("Steam returned an invalid EOS session ticket.");
                return;
            }
            string token = BitConverter.ToString(response.m_rgubTicket, 0, length).Replace("-", string.Empty);
            Action<bool, string, string> completed = pendingTicket;
            pendingTicket = null;
            Debug.Log("[NICO DRAW Steam] Created confirmed EOS Web API ticket (" + length
                + " bytes, audience " + EosTicketAudience + ").");
            completed?.Invoke(true, token, null);
        }

        private void FailTicket(string error)
        {
            Action<bool, string, string> completed = pendingTicket;
            CancelTicket();
            completed?.Invoke(false, null, error);
        }

        internal static void ReleaseTicket()
        {
            instance?.CancelTicket();
        }

        private void CancelTicket()
        {
            pendingTicket = null;
            if (!initialized || activeTicket == HAuthTicket.Invalid) return;
            SteamUser.CancelAuthTicket(activeTicket);
            activeTicket = HAuthTicket.Invalid;
        }

        private void OnDestroy()
        {
            if (instance != this) return;
            CancelTicket();
            ticketResponse?.Dispose();
            if (initialized)
            {
                SteamAchievements.Shutdown();
                SteamAPI.Shutdown();
            }
            initialized = false;
            instance = null;
        }
    }
}
#endif
