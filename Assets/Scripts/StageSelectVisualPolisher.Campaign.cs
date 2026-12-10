using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed partial class StageSelectVisualPolisher
    {
        private StageManager campaignManager;
        private StageSelectButtonCommand tooltipOwner;
        private RectTransform requirementsCard;
        private Text requirementsTitle, requirementsText, progressTitle, progressNumber;
        private RectTransform progressFill;
        private bool choicesLocked;

        private void BindProgress()
        {
            campaignManager = FindFirstObjectByType<StageManager>();
            if (campaignManager != null) campaignManager.CampaignProgressChanged += RefreshProgressPresentation;
        }

        private void UnbindProgress()
        {
            if (campaignManager != null) campaignManager.CampaignProgressChanged -= RefreshProgressPresentation;
            HideUnlockRequirements(tooltipOwner);
        }

        internal void SetChoicesLocked(bool locked)
        {
            choicesLocked = locked;
            RefreshProgressPresentation();
        }

        private void RefreshProgressPresentation()
        {
            if (campaignManager == null) return;
            ulong mask = campaignManager.CampaignProgress;
            int count = StageProgressStore.Count(mask);
            bool ready = campaignManager.HasCampaignProgress;
            bool editing = campaignManager.StageSelectEditMode;
            string scope = campaignManager.CampaignProgressScope;
            Font font = null;
            foreach (var command in GetComponentsInChildren<StageSelectButtonCommand>(true))
            {
                var button = command.GetComponent<Button>();
                font ??= FindStageButtonLabel(button)?.font;
                bool allowed = DemoAccessPolicy.IsStageAllowed(command.StageId);
                bool locked = !DemoAccessPolicy.IsDemoBuild && !StageProgressStore.IsUnlocked(mask, command.StageId);
                bool showLock = locked && !editing;
                button.interactable = !choicesLocked && allowed && (editing || !locked);
                Color paper = showLock ? new Color(.81f, .81f, .78f) : GetStageButtonPaperColor(command.StageId);
                Color ink = showLock ? new Color(.49f, .46f, .41f) : GetStageButtonInkColor(command.StageId);
                button.GetComponent<StageCardHover>()?.SetColors(paper, Color.Lerp(paper, ink, .22f));
                var spill = command.transform.Find("StageInkSpill");
                if (spill != null) spill.gameObject.SetActive(!showLock);
                Text label = FindStageButtonLabel(button);
                if (label != null) label.color = showLock ? new Color(.34f, .32f, .29f) : new Color(.12f, .09f, .07f);
                var badge = command.transform.Find("CampaignStageBadge")?.GetComponent<CampaignStageBadge>();
                if (badge == null)
                {
                    var rect = CreateCampaignRect("CampaignStageBadge", command.transform, Vector2.zero,
                        Vector2.zero, Vector2.zero);
                    rect.anchorMax = Vector2.one;
                    badge = rect.gameObject.AddComponent<CampaignStageBadge>();
                    badge.raycastTarget = false;
                }
                badge.transform.SetAsLastSibling();
                badge.SetState(scope, ready, locked, !editing && allowed, allowed,
                    StageProgressStore.IsCleared(mask, command.StageId));
            }

            EnsureProgressPanel(font != null ? font : DoodleRuntimeAssets.HandwrittenFont);
            progressNumber.transform.parent.SetAsLastSibling();
            progressNumber.font = progressTitle.font = LocalizationManager.LoadCurrentFont(font ?? DoodleRuntimeAssets.HandwrittenFont);
            progressTitle.text = LocalizationManager.T("campaign_cleared");
            progressNumber.text = ready ? $"{count}/{StageProgressStore.StageCount}" : $"\u2014/{StageProgressStore.StageCount}";
            progressFill.anchorMax = new Vector2(count / (float)StageProgressStore.StageCount, 1f);
            SketchbookUiPilot.Refresh(gameObject,SketchbookUiPilot.Screen.StageSelect);
            if (tooltipOwner != null)
            {
                if (editing) HideUnlockRequirements(tooltipOwner);
                else ShowUnlockRequirements(tooltipOwner);
            }
        }

        internal void ShowUnlockRequirements(StageSelectButtonCommand command)
        {
            if (campaignManager == null || command == null || DemoAccessPolicy.IsDemoBuild
                || campaignManager.StageSelectEditMode || !command.gameObject.activeInHierarchy) return;
            ulong mask = campaignManager.CampaignProgress;
            StageProgressStore.GetRequirements(command.StageId, out int count, out string previous);
            if (StageProgressStore.IsUnlocked(mask, command.StageId))
            {
                HideUnlockRequirements(command);
                return;
            }

            if (requirementsCard == null)
            {
                requirementsCard = CreateCampaignRect("CampaignUnlockNote", transform, Vector2.one * .5f,
                    Vector2.zero, new Vector2(350f, 112f));
                ApplyNote(requirementsCard, new Color(1f, .96f, .79f));
                Font font = FindStageButtonLabel(command.GetComponent<Button>())?.font;
                requirementsTitle = CreateCampaignText(requirementsCard, font, 22, new Vector2(0f, 31f), new Vector2(330f, 38f));
                requirementsText = CreateCampaignText(requirementsCard, font, 18, new Vector2(0f, -15f), new Vector2(330f, 65f));
            }
            tooltipOwner = command;
            requirementsCard.gameObject.SetActive(true);
            requirementsCard.SetAsLastSibling();
            requirementsText.font = requirementsTitle.font = LocalizationManager.LoadCurrentFont(
                FindStageButtonLabel(command.GetComponent<Button>())?.font ?? DoodleRuntimeAssets.HandwrittenFont);
            requirementsTitle.text = LocalizationManager.T("campaign_locked_title");
            string lines = count > 0 ? LocalizationManager.Format("campaign_locked_count", count, StageProgressStore.Count(mask)) : string.Empty;
            if (previous != null)
                lines += (lines.Length > 0 ? "\n" : string.Empty) + LocalizationManager.Format("campaign_locked_previous", previous);
            requirementsText.text = campaignManager.HasCampaignProgress ? lines : LocalizationManager.T("campaign_waiting_progress");
            RectTransform panel = (RectTransform)transform;
            Vector2 point = panel.InverseTransformPoint(command.transform.position);
            Rect bounds = panel.rect;
            point.x = Mathf.Clamp(point.x, bounds.xMin + 180f, bounds.xMax - 180f);
            point.y = Mathf.Clamp(point.y + 85f, bounds.yMin + 59f, bounds.yMax - 59f);
            requirementsCard.anchoredPosition = point - bounds.center;
        }

        internal void HideUnlockRequirements(StageSelectButtonCommand command)
        {
            if (tooltipOwner != command) return;
            tooltipOwner = null;
            if (requirementsCard != null) requirementsCard.gameObject.SetActive(false);
        }

        private void EnsureProgressPanel(Font font)
        {
            if (progressTitle != null) return;
            RectTransform note = CreateCampaignRect("CampaignClearCounter", transform, Vector2.one,
                new Vector2(-137f, -57f), new Vector2(218f, 88f));
            ApplyNote(note, new Color(.98f, .93f, .70f));
            progressTitle = CreateCampaignText(note, font, 16, new Vector2(0f, 25f), new Vector2(196f, 31f));
            progressNumber = CreateCampaignText(note, font, 34, new Vector2(0f, -3f), new Vector2(196f, 49f));
            progressNumber.name = "CampaignClearCount";
            RectTransform bar = CreateCampaignRect("Progress Track", note, Vector2.one * .5f,
                new Vector2(0f, -31f), new Vector2(170f, 6f));
            var track = bar.gameObject.AddComponent<Image>();
            track.color = new Color(.76f, .69f, .49f);
            track.raycastTarget = false;
            progressFill = CreateCampaignRect("Progress Ink", bar, Vector2.zero, Vector2.zero, Vector2.zero);
            progressFill.anchorMax = Vector2.up;
            var fill = progressFill.gameObject.AddComponent<Image>();
            fill.color = new Color(.24f, .59f, .42f);
            fill.raycastTarget = false;
        }

        private static void ApplyNote(RectTransform rect, Color tint)
        {
            Image paper = rect.gameObject.AddComponent<Image>();
            DoodlePaperUi.Apply(paper, tint);
            paper.raycastTarget = false;
            Outline frame = rect.gameObject.AddComponent<Outline>();
            frame.effectColor = new Color(.46f, .33f, .17f, .56f);
            frame.effectDistance = new Vector2(1.5f, -1.5f);
        }

        private static Text CreateCampaignText(Transform parent, Font font, int size, Vector2 position, Vector2 bounds)
        {
            RectTransform rect = CreateCampaignRect("Label", parent, Vector2.one * .5f, position, bounds);
            Text text = rect.gameObject.AddComponent<Text>();
            LocalizedUiTextPresenter.Bind(text);
            text.font = LocalizationManager.LoadCurrentFont(font);
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = new Color(.23f, .16f, .10f);
            text.raycastTarget = false;
            return text;
        }

        private static RectTransform CreateCampaignRect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }
    }

    internal sealed class CampaignStageBadge : MaskableGraphic
    {
        private string scope;
        private bool known, locked, showLock, cleared, pending;
        private float animationEnd;

        internal void SetState(string newScope, bool ready, bool isLocked, bool displayLock, bool displayClear, bool isCleared)
        {
            if (scope != newScope) { scope = newScope; known = pending = false; animationEnd = 0f; }
            if (ready)
            {
                pending |= known && locked && !isLocked;
                known = true;
            }
            locked = isLocked;
            showLock = displayLock;
            cleared = displayClear && isCleared;
            if (isActiveAndEnabled) PlayPending();
            SetVerticesDirty();
        }

        protected override void OnEnable() { base.OnEnable(); PlayPending(); }
        private void PlayPending()
        {
            if (!pending || !showLock) return;
            pending = false;
            animationEnd = Time.unscaledTime + 1.45f;
        }

        private void Update()
        {
            if (animationEnd == 0f) return;
            if (Time.unscaledTime >= animationEnd) animationEnd = 0f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            if (cleared)
            {
                Vector2 check = new Vector2(rect.xMin + 23f, rect.center.y);
                Disc(mesh, check, 12f, new Color(.16f, .50f, .31f));
                Stroke(mesh, check + new Vector2(-6f, 0f), check + new Vector2(-2f, -4f), 2.8f, Color.white);
                Stroke(mesh, check + new Vector2(-2f, -4f), check + new Vector2(6f, 5f), 2.8f, Color.white);
            }
            if (!showLock) return;
            float remaining = Mathf.Clamp01((animationEnd - Time.unscaledTime) / 1.45f);
            if (!locked && remaining == 0f) return;
            Vector2 center = new Vector2(rect.xMax - 24f, rect.center.y);
            Color ink = new Color(.25f, .22f, .19f);
            if (remaining > 0f)
            {
                ink = new Color(.65f, .35f, .05f, Mathf.Min(1f, remaining * 3f));
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * Mathf.PI / 4f;
                    Vector2 ray = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Stroke(mesh, center + ray * (11f + 4f * (1f - remaining)), center + ray * (15f + 5f * (1f - remaining)), 2f,
                        new Color(1f, .63f, .12f, ink.a));
                }
            }
            Disc(mesh, center, 15f, new Color(1f, .96f, .85f, ink.a));
            float lift = remaining > 0f ? 2.5f : 0f;
            float right = remaining > 0f ? 3f : 0f;
            Vector2 shackle = center + new Vector2(right, lift);
            Stroke(mesh, shackle + new Vector2(-5f, 0f), shackle + new Vector2(-5f, 6f), 2.6f, ink);
            Stroke(mesh, shackle + new Vector2(-5f, 6f), shackle + new Vector2(-3f, 9f), 2.6f, ink);
            Stroke(mesh, shackle + new Vector2(-3f, 9f), shackle + new Vector2(3f, 9f), 2.6f, ink);
            Stroke(mesh, shackle + new Vector2(3f, 9f), shackle + new Vector2(5f, 6f), 2.6f, ink);
            Stroke(mesh, shackle + new Vector2(5f, 6f), shackle + new Vector2(5f, 0f), 2.6f, ink);
            Stroke(mesh, center + new Vector2(-8f, -4f), center + new Vector2(8f, -4f), 12f, ink);
            Stroke(mesh, center + new Vector2(0f, -2f), center + new Vector2(0f, -7f), 2.2f,
                new Color(1f, .93f, .68f, ink.a));
        }

        private static void Disc(VertexHelper mesh, Vector2 center, float radius, Color color)
        {
            const int sides = 20;
            int index = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i < sides; i++)
            {
                float angle = -i * 2f * Mathf.PI / sides;
                mesh.AddVert(center + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), color, Vector2.zero);
                mesh.AddTriangle(index, index + 1 + i, index + 1 + (i + 1) % sides);
            }
        }

        private static void Stroke(VertexHelper mesh, Vector2 from, Vector2 to, float width, Color color)
        {
            Vector2 axis = (to - from).normalized;
            Vector2 normal = new Vector2(-axis.y, axis.x) * (width * .5f);
            int index = mesh.currentVertCount;
            mesh.AddVert(from - normal, color, Vector2.zero);
            mesh.AddVert(from + normal, color, Vector2.zero);
            mesh.AddVert(to + normal, color, Vector2.zero);
            mesh.AddVert(to - normal, color, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
