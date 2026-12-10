using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    /// <summary>Low-key title-only movement and paper margins decoration.</summary>
    public sealed class TitleSketchbookAmbient : MonoBehaviour
    {
        private static readonly string[] Motifs = { "paper-airplane", "butterfly", "balloon", "hot-air-balloon", "feather" };
        private static readonly string[] MarginDoodles = { "cat-face", "star", "mushroom", "flower", "sunflower" };
        private const int PoolSize = 48;
        private const float TwoPi = Mathf.PI * 2f;

        private sealed class Traveler
        {
            public Image image;
            public int motif;
            public float age, lifetime, x, y, startX, startY, speed, phase, amplitude, frequency, rotation, rotationSpeed, size, alpha;
            public bool active;
        }

        private readonly List<Traveler> travelers = new List<Traveler>(PoolSize);
        private readonly List<Image> doodles = new List<Image>(5);
        private readonly Sprite[] motifSprites = new Sprite[5];
        private RectTransform root;
        private RectTransform panel;
        private RectTransform menuLayer;
        private bool menuMode, stageSelection;
        private float nextSpawn;
        private int previousMotif = -1;
        private int activeTravelerCount;

        public int ActiveTravelerCount => activeTravelerCount;
        public int PoolCapacity => travelers.Count;

        public static void Ensure(Transform titlePanel)
        {
            if (titlePanel == null) return;
            var component = titlePanel.GetComponent<TitleSketchbookAmbient>();
            if (component == null) component = titlePanel.gameObject.AddComponent<TitleSketchbookAmbient>();
            component.Build();
        }

        public static TitleSketchbookAmbient EnsureMenu(Transform target,RectTransform layer,bool stageSelect)
        {
            var component=target.GetComponent<TitleSketchbookAmbient>();
            if(component==null)component=target.gameObject.AddComponent<TitleSketchbookAmbient>();
            component.menuMode=true;component.stageSelection=stageSelect;component.menuLayer=layer;component.Build();
            foreach(var doodle in component.doodles)if(doodle!=null)doodle.gameObject.SetActive(false);
            return component;
        }
        private void OnEnable() { Build(); }
        private void OnDisable()
        {
            for (int i=0;i<travelers.Count;i++) if(travelers[i].active) Deactivate(travelers[i]);
            nextSpawn=Time.unscaledTime+Random.Range(3f,8f);
        }

        private void Build()
        {
            panel = transform as RectTransform;
            if (panel == null) return;
            if (root != null)
            {
                PlaceRootInFrontOfPaper();
                return;
            }
            for (int i = 0; i < Motifs.Length; i++) motifSprites[i] = Load(Motifs[i]);
            var go = new GameObject("TitleSketchbookAmbient", typeof(RectTransform));
            root = go.GetComponent<RectTransform>(); root.SetParent(transform, false);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one; root.offsetMin = root.offsetMax = Vector2.zero;
            PlaceRootInFrontOfPaper();
            Vector2[] spots = { new Vector2(.035f,.14f), new Vector2(.37f,.12f), new Vector2(.035f,.86f), new Vector2(.37f,.88f), new Vector2(.22f,.06f) };
            for (int i = 0; i < 5; i++)
            {
                Image image = MakeImage("Margin doodle " + i);
                image.sprite = Load(MarginDoodles[i]); image.color = new Color(1, 1, 1, .52f);
                image.rectTransform.anchorMin = image.rectTransform.anchorMax = spots[i];
                image.rectTransform.anchoredPosition = new Vector2(Random.Range(-12, 13), Random.Range(-12, 13));
                image.rectTransform.sizeDelta = new Vector2(53, 53); image.rectTransform.localRotation = Quaternion.Euler(0, 0, Random.Range(-18, 19));
                doodles.Add(image);
            }
            for (int i = 0; i < PoolSize; i++)
            {
                var traveler = new Traveler { image = MakeImage("Passing paper doodle " + i) };
                traveler.image.gameObject.SetActive(false);
                travelers.Add(traveler);
            }
            nextSpawn = Time.unscaledTime + Random.Range(3f, 8f);
        }

        private void PlaceRootInFrontOfPaper()
        {
            if(menuMode&&menuLayer!=null)
            {
                root.SetParent(menuLayer,false);
                root.anchorMin=stageSelection?Vector2.zero:new Vector2(.425f,0);root.anchorMax=Vector2.one;root.offsetMin=root.offsetMax=Vector2.zero;
                root.SetAsFirstSibling();menuLayer.Find("PilotPaper")?.SetAsFirstSibling();
                return;
            }
            Transform paper = transform.Find("SketchbookLeftPaper");
            if (paper != null) root.SetSiblingIndex(paper.GetSiblingIndex() + 1);
            else root.SetAsFirstSibling();
        }

        private Image MakeImage(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(root, false);
            Image image = go.GetComponent<Image>(); image.raycastTarget = false; image.preserveAspect = true;
            return image;
        }

        private static Sprite Load(string key) => Resources.Load<Sprite>("StageDecorations/CrayonSet/" + key);

        private int ChooseMotif()
        {
            int motif = previousMotif < 0 ? Random.Range(0, Motifs.Length) : Random.Range(0, Motifs.Length - 1);
            if (previousMotif >= 0 && motif >= previousMotif) motif++;
            previousMotif = motif;
            return motif;
        }

        private int BurstCount(int motif)
        {
            switch (motif)
            {
                case 0: return Random.Range(12, 23);
                case 1: return Random.Range(12, 19);
                case 2: return Random.Range(10, 17);
                case 3: return Random.Range(8, 13);
                default: return Random.Range(16, 25);
            }
        }

        private Traveler FindFreeTraveler()
        {
            for (int i = 0; i < travelers.Count; i++) if (!travelers[i].active) return travelers[i];
            return null;
        }

        private void SpawnBurst(int motif)
        {
            Sprite sprite = motifSprites[motif];
            if (sprite == null) return;
            int count = BurstCount(motif);
            float direction = motif == 0 || motif == 1 || motif == 4 ? (Random.value > .5f ? 1f : -1f) : 1f;
            float baseX = motif < 2
                ? (direction > 0f ? Random.Range(-.18f, -.08f) : Random.Range(1.08f, 1.18f))
                : motif < 4 ? Random.Range(.5f, .88f) : Random.Range(.5f, .95f);
            float baseY = motif < 2 ? Random.Range(.2f,.8f) : motif < 4 ? Random.Range(-.12f,.05f) : Random.Range(1.04f,1.15f);
            if(menuMode&&stageSelection)
            {
                // Stage cards occlude these background travelers. Keep the formation
                // in the paper margins so stage numbers and locks stay unobstructed.
                if(motif<2)baseY=motif==0?.90f:.055f;
                else baseX=Random.value>.5f?.025f:.975f;
            }
            float baseSize = menuMode&&stageSelection?Random.Range(34f,50f):Random.Range(48f,80f);
            float baseSpeed = motif == 0 ? Random.Range(.105f,.155f) : motif == 1 ? Random.Range(.09f,.13f) : motif == 2 ? Random.Range(.08f,.12f) : motif == 3 ? Random.Range(.065f,.095f) : Random.Range(.08f,.11f);
            for (int i = 0; i < count; i++)
            {
                Traveler t = FindFreeTraveler();
                if (t == null) break;
                t.motif = motif; t.age = -i * Random.Range(.075f, .17f); t.lifetime = Random.Range(8f, 14f);
                float formation = i / Mathf.Max(1f,count-1f);
                t.startX = motif < 2 ? baseX - direction * formation * .42f + (Random.value-.5f)*.08f : baseX + (Random.value-.5f)*.22f;
                t.startY = motif < 2 ? baseY + (Random.value-.5f)*(menuMode&&stageSelection?.065f:.42f) : baseY + (Random.value-.5f)*.06f;
                t.x = t.startX; t.y = t.startY; t.speed = baseSpeed * Random.Range(.78f, 1.22f) * direction;
                t.phase = Random.Range(0f, TwoPi); t.amplitude = Random.Range(.012f,.045f); t.frequency = Random.Range(1.1f,2.2f);
                t.rotation = Random.Range(-22f,22f); t.rotationSpeed = Random.Range(-28f,28f);
                t.size = baseSize * Random.Range(.78f,1.18f); t.alpha = Random.Range(.45f,.62f);
                t.image.sprite = sprite; t.image.color = new Color(1,1,1,0);
                t.image.gameObject.SetActive(true); t.active = true; activeTravelerCount++;
                ApplyTraveler(t);
            }
        }

        private void ApplyTraveler(Traveler t)
        {
            RectTransform rect = t.image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(t.x, t.y);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(t.size,t.size);
            rect.localScale = new Vector3(t.speed < 0f ? -1f : 1f,1f,1f);
            rect.localRotation = Quaternion.Euler(0,0,t.rotation);
        }

        private void Deactivate(Traveler t)
        {
            t.active = false; t.image.gameObject.SetActive(false); activeTravelerCount--;
        }

#if UNITY_EDITOR
        public void ReviewMotif(int index)
        {
            Build();
            for (int i=0;i<travelers.Count;i++) if (travelers[i].active) Deactivate(travelers[i]);
            int motif = Mathf.Clamp(index,0,Motifs.Length-1);
            previousMotif = motif;
            SpawnBurst(motif);
            // Advance the stagger so the whole formation is visible immediately in editor screenshots.
            for (int i=0;i<travelers.Count;i++)
            {
                Traveler t=travelers[i];
                if (!t.active) continue;
                t.age += 5f;
                if (t.age < 0f) t.age = 0f;
                UpdateTraveler(t,0f);
            }
            nextSpawn=Time.unscaledTime+20f;
        }
#endif

        private void UpdateTraveler(Traveler t, float deltaTime)
        {
            t.age += deltaTime;
            if (t.age >= t.lifetime) { Deactivate(t); return; }
            if (t.age < 0f) { Color waiting=t.image.color; waiting.a=0f; t.image.color=waiting; return; }
            float life = Mathf.Clamp01(t.age / t.lifetime);
            float wave = Mathf.Sin(t.phase + t.age * t.frequency) * t.amplitude;
            switch (t.motif)
            {
                case 0: t.x = t.startX + t.speed * t.age; t.y = t.startY + wave * .45f; t.rotation = Mathf.Sin(t.phase+t.age*2.5f)*8f; break;
                case 1: t.x = t.startX + t.speed * t.age; t.y = t.startY + wave * 1.5f; t.rotation = Mathf.Sin(t.phase+t.age*3.2f)*15f; break;
                case 2: t.y = t.startY + t.age * Mathf.Abs(t.speed) + wave*.35f; t.x = t.startX + wave*.7f; t.rotation = Mathf.Sin(t.phase+t.age)*5f; break;
                case 3: t.y = t.startY + t.age * Mathf.Abs(t.speed) + wave*.2f; t.x=t.startX+wave*.38f; t.rotation=Mathf.Sin(t.phase+t.age*.8f)*3f; break;
                default: t.x=t.startX+t.speed*t.age*.52f+Mathf.Sin(t.phase+t.age*1.7f)*.018f; t.y=t.startY-t.age*.09f+Mathf.Sin(t.phase+t.age*1.7f)*.035f; t.rotation=t.rotationSpeed*t.age; break;
            }
            if (t.motif < 2 && ((t.speed > 0f && t.x > 1.2f) || (t.speed < 0f && t.x < -.2f))) { Deactivate(t); return; }
            if ((t.motif == 2 || t.motif == 3) && t.y > 1.2f) { Deactivate(t); return; }
            if (t.motif == 4 && t.y < -.2f) { Deactivate(t); return; }
            float edgeFade = Mathf.Clamp01(Mathf.Min(Mathf.InverseLerp(-.16f,.06f,t.x),Mathf.InverseLerp(1.16f,.94f,t.x)));
            float alpha = t.alpha * Mathf.Clamp01(Mathf.Min(life*5f,(1f-life)*5f));
            if (t.motif < 2) alpha *= edgeFade;
            Color color=t.image.color; color.a=alpha; t.image.color=color;
            ApplyTraveler(t);
        }

        private void Update()
        {
            bool visible = panel != null && panel.gameObject.activeInHierarchy && (menuMode||TitleSketchbookController.OwnsTitleInput);
            if (root != null && root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
            if (!visible)
            {
                for (int i = 0; i < travelers.Count; i++) if (travelers[i].active) Deactivate(travelers[i]);
                return;
            }
            float deltaTime=Time.unscaledDeltaTime;
            for (int i = 0; i < travelers.Count; i++) if (travelers[i].active) UpdateTraveler(travelers[i],deltaTime);
            if (Time.unscaledTime < nextSpawn) return;
            nextSpawn=Time.unscaledTime+Random.Range(8f,14f);
            SpawnBurst(ChooseMotif());
        }
    }
}
