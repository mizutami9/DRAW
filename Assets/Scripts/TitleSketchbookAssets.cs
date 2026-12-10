using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    internal static class TitleSketchbookAssets
    {
        private static Sprite button;
        private static Sprite logo;
        private static Sprite binding;
        private static Material buttonMaterial;
        internal static Material ButtonMaterial
        {
            get
            {
                if (buttonMaterial == null)
                {
                    Shader shader = Resources.Load<Shader>("UI/TitleRenewal/TitlePaper");
                    if (shader != null) buttonMaterial = new Material(shader) { name = "Title pencil paper tint" };
                }
                return buttonMaterial;
            }
        }
        internal static Sprite Binding
        {
            get
            {
                if (binding == null)
                {
                    Sprite source = Resources.Load<Sprite>("UI/TitleRenewal/binding-loop-v1");
                    float factor = source.texture.width / 1024f;
                    binding = Sprite.Create(source.texture, new Rect(240 * factor, 20 * factor, 530 * factor, 1510 * factor), Vector2.one * .5f, 100);

                }
                return binding;
            }
        }
        internal static Sprite Button
        {
            get
            {
                if (button != null) return button;
                Sprite source = Resources.Load<Sprite>("UI/TitleRenewal/button-paper-v1");
                if (source == null) return DoodleRuntimeAssets.PaperCardSprite;
                // Crop transparent export padding without resampling or altering the source art.
                float factor = source.texture.width / 2172f;
                button = Sprite.Create(source.texture, new Rect(146 * factor, 154 * factor, 1880 * factor, 416 * factor),
                    Vector2.one * .5f, 400f * factor, 0, SpriteMeshType.FullRect, new Vector4(92, 72, 92, 72) * factor);
                button.name = "Title paper button / nine slice";
                return button;
            }
        }
        internal static Sprite Logo(Sprite source)
        {
            if (logo == null && source != null)
            {
                float factor = source.texture.width / 612f;
                logo = Sprite.Create(source.texture, new Rect(81 * factor, 100 * factor, 464 * factor, 246 * factor), Vector2.one * .5f, 100 * factor);
                logo.name = "NICO DRAW / original logo, transparent margins trimmed";
            }
            return logo != null ? logo : source;
        }
    }

    // A real UI control state, independent of the paper texture and localized text.
    public sealed class TitleMenuButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        private Button button;
        private Image image;
        private Color normal;
        private bool hover, selected, pressed;
        private float scale = 1f;
        private GameObject focusArrow;
        internal void Configure(Color color)
        {
            button = GetComponent<Button>(); image = GetComponent<Image>(); normal = color;
            button.transition = Selectable.Transition.None;
            // Clear the previous theme's Selectable renderer tint as well as its transition.
            image.CrossFadeColor(Color.white, 0f, true, true);
            image.canvasRenderer.SetColor(Color.white);
            image.sprite = TitleSketchbookAssets.Button; image.type = Image.Type.Sliced;
            image.material = TitleSketchbookAssets.ButtonMaterial;
            image.preserveAspect = false; image.raycastTarget = true;
            foreach (Shadow effect in GetComponents<Shadow>()) effect.enabled = false;
            if (focusArrow == null)
            {
                focusArrow = new GameObject("Title focus indicator", typeof(RectTransform), typeof(Image));
                var rect = focusArrow.GetComponent<RectTransform>(); rect.SetParent(transform, false);
                rect.anchorMin = rect.anchorMax = new Vector2(0, .5f); rect.pivot = Vector2.one * .5f;
                rect.anchoredPosition = new Vector2(-24, 0); rect.sizeDelta = new Vector2(20, 20);
                var marker = focusArrow.GetComponent<Image>(); marker.sprite = DoodleRuntimeAssets.GetTitleMenuIconSprite(0);
                marker.color = new Color(.25f, .48f, .3f); marker.raycastTarget = false;
            }

        }
        private void OnDisable()
        {
            hover = selected = pressed = false; scale = 1f; transform.localScale = Vector3.one;
        }
        private void LateUpdate()
        {
            if (button == null || image == null) return;
            bool enabled = button.IsInteractable();
            if (focusArrow != null) focusArrow.SetActive(enabled && (hover || selected));
            float target = !enabled ? 1f : pressed ? .982f : hover || selected ? 1.018f : 1f;
            scale = Mathf.MoveTowards(scale, target, Time.unscaledDeltaTime * .7f);
            transform.localScale = Vector3.one * scale;
            image.color = !enabled ? Color.Lerp(normal, new Color(.7f, .69f, .65f, .6f), .7f)
                : pressed ? Color.Lerp(normal, new Color(.7f, .75f, .65f), .15f)
                : hover || selected ? Color.Lerp(normal, Color.white, .32f) : normal;
        }
        public void OnPointerEnter(PointerEventData e)
        {
            hover = true;
            if (button != null && !button.IsInteractable() && name == "TitleDrawButton")
                FindFirstObjectByType<UIManager>()?.ShowGameplayNotice(LocalizationManager.T("title_draw_unavailable_local_coop"));
        }
        public void OnPointerExit(PointerEventData e) { hover = false; pressed = false; }
        public void OnPointerDown(PointerEventData e) => pressed = true;
        public void OnPointerUp(PointerEventData e) => pressed = false;
        public void OnSelect(BaseEventData e) => selected = true;
        public void OnDeselect(BaseEventData e) { selected = false; pressed = false; }
    }
}
