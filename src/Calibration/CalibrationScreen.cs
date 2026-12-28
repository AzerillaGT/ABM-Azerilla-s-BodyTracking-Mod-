using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using GorillaLocomotion;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.Video;

namespace ABM
{
    class CalibrationScreen : MonoBehaviour
    {
        const float HoldSeconds = 4f;
        const float DarkIn = 1f, ItemIn = 0.6f, ItemDelay = 0.1f, Rise = 120f;
        const float FadeOut = 0.5f, DoneLength = 5f, DoneFade = 0.5f;

        public static bool IsOpen;
        static CalibrationScreen instance;

        readonly List<CanvasGroup> items = new List<CanvasGroup>();
        readonly List<RectTransform> slides = new List<RectTransform>();
        TMP_FontAsset font;
        VRRig monkey;
        Renderer[] lifted;
        Material[][] originals;
        int[] orders;
        GameObject panel, dim, donePanel;
        CanvasGroup dimFade, panelFade, doneFade;
        RectTransform doneSlide;
        VideoPlayer video;
        Image fill;
        TextMeshProUGUI subtitle;
        AudioSource loop, draw, done;
        float held, openedAt, closedAt, closedFrom, doneAt = -1f;
        bool comboWas, needRelease, closing;

        public static void Create(VRRig rig)
        {
            if (instance != null) return;
            GameObject go = new GameObject("ABM Calibration");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<CalibrationScreen>();
            instance.Setup(rig);
        }

        void Setup(VRRig rig)
        {
            monkey = rig;
            font = FindFont(rig);
            string folder = Path.Combine(Paths.PluginPath, "ABM");
            loop = Sound(Path.Combine(folder, "loop.wav"), true);
            draw = Sound(Path.Combine(folder, "draw.wav"), true);
            done = Sound(Path.Combine(folder, "done.wav"), false);

            video = gameObject.AddComponent<VideoPlayer>();
            video.playOnAwake = false;
            video.source = VideoSource.Url;
            video.url = Path.Combine(folder, "calibration.mp4");
            video.renderMode = VideoRenderMode.RenderTexture;
            video.targetTexture = new RenderTexture(1080, 1080, 0);
            video.audioOutputMode = VideoAudioOutputMode.None;
            video.isLooping = true;
            video.errorReceived += (player, message) => Debug.LogError("[ABM] video: " + message);
        }

        AudioSource Sound(string path, bool looped)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = looped;
            source.spatialBlend = 0f;
            StartCoroutine(Load(path, source));
            return source;
        }

        static IEnumerator Load(string path, AudioSource source)
        {
            string uri = new System.Uri(path).AbsoluteUri;
            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.WAV))
            {
                yield return request.SendWebRequest();
                if (string.IsNullOrEmpty(request.error)) source.clip = DownloadHandlerAudioClip.GetContent(request);
                else Debug.LogError("[ABM] audio " + path + ": " + request.error);
            }
        }

        void Update()
        {
            Animate();

            ControllerInputPoller input = ControllerInputPoller.instance;
            bool combo = UnityInput.Current.GetKey(KeyCode.F9) ||
                (input != null && input.leftControllerSecondaryButton && input.rightControllerSecondaryButton);
            bool pressed = combo && !comboWas;
            comboWas = combo;

            if (!IsOpen)
            {
                if (pressed && Settings.Enabled.Value) Show();
                return;
            }
            if (!Settings.Enabled.Value ||
                (input != null && input.leftControllerPrimaryButton && input.rightControllerPrimaryButton))
            {
                Close();
                return;
            }

            float age = Time.time - openedAt;
            if (age >= DarkIn && !video.isPlaying) video.Play();
            if (!combo) needRelease = false;
            bool holding = combo && !needRelease && age >= DarkIn;
            held = holding ? held + Time.deltaTime : 0f;
            if (holding && !draw.isPlaying) draw.Play();
            if (!holding) draw.Stop();

            SetProgress(held / HoldSeconds);
            subtitle.text = holding ? "HOLD STILL!\nKEEP HOLDING Y + B" : Subtitle(video.time);

            if (held >= HoldSeconds)
            {
                BodyTracker.CalibrateRequested = true;
                Close();
                done.Play();
                ShowDone();
            }
        }

        static float Ease(float x)
        {
            float rest = 1f - Mathf.Clamp01(x);
            return 1f - rest * rest * rest;
        }

        void Animate()
        {
            if (IsOpen)
            {
                float age = Time.time - openedAt;
                dimFade.alpha = Mathf.SmoothStep(0f, 1f, age / DarkIn);
                for (int i = 0; i < items.Count; i++)
                {
                    float shown = Ease((age - DarkIn - i * ItemDelay) / ItemIn);
                    items[i].alpha = shown;
                    slides[i].anchoredPosition = new Vector2(0f, -Rise * (1f - shown));
                }
            }
            else if (closing)
            {
                float rest = 1f - Mathf.Clamp01((Time.time - closedAt) / FadeOut);
                dimFade.alpha = closedFrom * rest;
                panelFade.alpha = rest;
                if (rest <= 0f) FinishClose();
            }

            if (doneAt < 0f) return;
            float time = Time.time - doneAt;
            doneFade.alpha = Mathf.Clamp01(Mathf.Min(time, DoneLength - time) / DoneFade);
            doneSlide.anchoredPosition = new Vector2(0f, -Rise * (1f - Ease(time / DoneFade)));
            if (time >= DoneLength) HideDone();
        }

        void SetProgress(float progress)
        {
            float width = 700f * Mathf.Clamp01(progress);
            fill.rectTransform.sizeDelta = new Vector2(width, 30f);
            fill.rectTransform.anchoredPosition = new Vector2(-350f + width * 0.5f, -390f);
        }

        static string Subtitle(double time)
        {
            if (time < 0.9) return "STAND STRAIGHT AND LOOK FORWARD";
            if (time < 3.9) return "STRETCH BOTH ARMS FORWARD";
            return "PRESS AND HOLD Y + B\nWITH YOUR THUMBS";
        }

        public static void Open()
        {
            if (instance != null && !IsOpen && Settings.Enabled.Value) instance.Show();
        }

        static void Place(GameObject board, Camera camera)
        {
            Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            board.transform.SetParent(null, false);
            board.transform.position = camera.transform.position + forward * 1.3f;
            board.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            board.transform.SetParent(GTPlayer.Instance.turnParent.transform, true);
        }

        void Show()
        {
            Camera camera = Camera.main;
            if (camera == null) return;
            HideDone();
            if (closing) FinishClose();
            if (panel == null || dim == null || donePanel == null) Build(camera);

            Place(panel, camera);
            panel.SetActive(true);
            dim.SetActive(true);
            panelFade.alpha = 1f;

            Drop();
            Lift();
            IsOpen = true;
            openedAt = Time.time;
            held = 0f;
            needRelease = true;
            SetProgress(0f);
            video.Stop();
            video.Prepare();
            loop.Play();
            Animate();
        }

        void Close()
        {
            IsOpen = false;
            closing = true;
            closedAt = Time.time;
            closedFrom = dimFade.alpha;
            loop.Stop();
            draw.Stop();
        }

        void FinishClose()
        {
            closing = false;
            video.Stop();
            panel.SetActive(false);
            dim.SetActive(false);
            if (doneAt < 0f) Drop();
        }

        void ShowDone()
        {
            Camera camera = Camera.main;
            if (camera == null) return;
            Place(donePanel, camera);
            donePanel.SetActive(true);
            doneFade.alpha = 0f;
            doneAt = Time.time;
        }

        void HideDone()
        {
            if (doneAt < 0f) return;
            doneAt = -1f;
            donePanel.SetActive(false);
            if (!IsOpen && !closing) Drop();
        }

        static GameObject Child(GameObject parent)
        {
            GameObject go = new GameObject("group");
            go.transform.SetParent(parent.transform, false);
            go.AddComponent<RectTransform>();
            return go;
        }

        GameObject Group()
        {
            GameObject go = Child(panel);
            slides.Add(go.GetComponent<RectTransform>());
            items.Add(go.AddComponent<CanvasGroup>());
            return go;
        }

        void Build(Camera camera)
        {
            if (panel != null) Destroy(panel);
            if (dim != null) Destroy(dim);
            if (donePanel != null) Destroy(donePanel);
            items.Clear();
            slides.Clear();

            dim = MakeCanvas("ABM Dim", 30000, new Vector2(4000f, 4000f));
            dim.transform.SetParent(camera.transform, false);
            dim.transform.localPosition = new Vector3(0f, 0f, 0.4f);
            dimFade = dim.AddComponent<CanvasGroup>();
            Box(dim, 0f, 0f, 4000f, 4000f, new Color(0f, 0f, 0f, 0.85f));

            panel = MakeCanvas("ABM Panel", 30001, new Vector2(900f, 1200f));
            panelFade = panel.AddComponent<CanvasGroup>();
            Label(Group(), 520f, 70f, 40f).text = "AZERILLA'S BODYTRACKING MOD (ABM)";
            subtitle = Label(Group(), 425f, 120f, 46f);
            RawImage screen = Element<RawImage>(Group(), 0f, 0f, 700f, 700f);
            screen.texture = video.targetTexture;
            screen.material = OnTop();
            GameObject bar = Group();
            Box(bar, 0f, -390f, 700f, 30f, new Color(1f, 1f, 1f, 0.25f));
            fill = Box(bar, -350f, -390f, 0f, 30f, new Color(0.3f, 0.9f, 0.4f, 1f));
            Label(Group(), -465f, 90f, 34f).text = "HOLD Y + B TO CALIBRATE\nX + A TO CANCEL";

            donePanel = MakeCanvas("ABM Done", 30002, new Vector2(900f, 400f));
            doneFade = donePanel.AddComponent<CanvasGroup>();
            GameObject message = Child(donePanel);
            doneSlide = message.GetComponent<RectTransform>();
            Label(message, 0f, 200f, 130f).text = "Done!";
            donePanel.SetActive(false);
        }

        static GameObject MakeCanvas(string name, int order, Vector2 size)
        {
            GameObject go = new GameObject(name);
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = order;
            go.GetComponent<RectTransform>().sizeDelta = size;
            go.transform.localScale = Vector3.one * 0.001f;
            return go;
        }

        static T Element<T>(GameObject parent, float x, float y, float w, float h) where T : Graphic
        {
            GameObject go = new GameObject("ui");
            go.transform.SetParent(parent.transform, false);
            T element = go.AddComponent<T>();
            element.rectTransform.sizeDelta = new Vector2(w, h);
            element.rectTransform.anchoredPosition = new Vector2(x, y);
            return element;
        }

        void Lift()
        {
            lifted = monkey.GetComponentsInChildren<Renderer>();
            originals = new Material[lifted.Length][];
            orders = new int[lifted.Length];
            for (int i = 0; i < lifted.Length; i++)
            {
                originals[i] = lifted[i].sharedMaterials;
                orders[i] = lifted[i].sortingOrder;
                Material[] copies = new Material[originals[i].Length];
                for (int j = 0; j < copies.Length; j++)
                {
                    if (originals[i][j] == null) continue;
                    copies[j] = new Material(originals[i][j]);
                    copies[j].renderQueue = originals[i][j].renderQueue <= 2500 ? 3900 : 3901;
                }
                lifted[i].sharedMaterials = copies;
                lifted[i].sortingOrder = 32000;
            }
        }

        void Drop()
        {
            if (lifted == null) return;
            for (int i = 0; i < lifted.Length; i++)
            {
                if (lifted[i] == null) continue;
                foreach (Material copy in lifted[i].sharedMaterials)
                    if (copy != null) Destroy(copy);
                lifted[i].sharedMaterials = originals[i];
                lifted[i].sortingOrder = orders[i];
            }
            lifted = null;
        }

        static Material OnTop()
        {
            Material material = new Material(Graphic.defaultGraphicMaterial);
            material.SetInt("unity_GUIZTestMode", 8);
            return material;
        }

        static Image Box(GameObject parent, float x, float y, float w, float h, Color color)
        {
            Image image = Element<Image>(parent, x, y, w, h);
            image.color = color;
            image.material = OnTop();
            return image;
        }

        TextMeshProUGUI Label(GameObject parent, float y, float h, float size)
        {
            TextMeshProUGUI text = Element<TextMeshProUGUI>(parent, 0f, y, 900f, h);
            if (font != null) text.font = font;
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.fontMaterial.SetInt("unity_GUIZTestMode", 8);
            return text;
        }

        static TMP_FontAsset FindFont(VRRig rig)
        {
            foreach (FieldInfo field in typeof(VRRig).GetFields(AccessTools.all))
            {
                TMP_Text nameTag = field.GetValue(rig) as TMP_Text;
                if (nameTag != null && nameTag.font != null)
                {
                    Debug.Log("[ABM] font: " + nameTag.font.name);
                    return nameTag.font;
                }
            }
            Dictionary<TMP_FontAsset, int> used = new Dictionary<TMP_FontAsset, int>();
            TMP_FontAsset best = null;
            foreach (TMP_Text text in Resources.FindObjectsOfTypeAll<TMP_Text>())
            {
                if (text.font == null) continue;
                int count;
                used.TryGetValue(text.font, out count);
                used[text.font] = count + 1;
                if (best == null || used[text.font] > used[best]) best = text.font;
            }
            Debug.Log("[ABM] font: " + (best != null ? best.name : "default"));
            return best;
        }
    }
}
