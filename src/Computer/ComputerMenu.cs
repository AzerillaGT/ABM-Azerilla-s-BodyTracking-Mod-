using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ABM
{
    class ComputerMenu : MonoBehaviour
    {
        static ComputerMenu instance;
        static float lastPress;
        static readonly List<Component> screens = new List<Component>();
        readonly Dictionary<Component, string> written = new Dictionary<Component, string>();
        readonly List<Scene> loadedScenes = new List<Scene>();
        float hookAt, scanAt;
        int retries, hooked;

        public static void Create()
        {
            if (instance != null) return;
            GameObject go = new GameObject("ABM Computer");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ComputerMenu>();
            instance.Setup();
        }

        void Setup()
        {
            Harmony harmony = new Harmony(Plugin.Guid + ".computer");
            HarmonyMethod postfix = new HarmonyMethod(typeof(ComputerMenu), "OnText");
            harmony.Patch(AccessTools.PropertySetter(typeof(TMP_Text), "text"), postfix: postfix);
            harmony.Patch(AccessTools.PropertySetter(typeof(Text), "text"), postfix: postfix);
            hookAt = Time.time + 1f;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            loadedScenes.Add(scene);
            hookAt = Time.time + 2f;
        }

        static void OnText(Component __instance, string value)
        {
            if (IsItemsPage(value) && !screens.Contains(__instance)) screens.Add(__instance);
        }

        void LateUpdate()
        {
            if (hookAt > 0f && Time.time >= hookAt)
            {
                hookAt = 0f;
                HookKeyboards();
            }
            if (scanAt > 0f && Time.time >= scanAt)
            {
                scanAt = 0f;
                foreach (TMP_Text text in FindObjectsOfType<TMP_Text>()) OnText(text, text.text);
                foreach (Text text in FindObjectsOfType<Text>()) OnText(text, text.text);
            }
            for (int i = screens.Count - 1; i >= 0; i--)
            {
                if (screens[i] == null) screens.RemoveAt(i);
                else Write(screens[i]);
            }
        }

        static bool Has(string value, string part)
        {
            return value.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool IsItemsPage(string value)
        {
            return value != null && value.Length > 40 && (Has(value, "ITEM PARTICLES") || Has(value, "INSTRUMENT VOLUME"));
        }

        static string Read(Component screen)
        {
            TMP_Text tmp = screen as TMP_Text;
            return tmp != null ? tmp.text : ((Text)screen).text;
        }

        static bool OnItems()
        {
            foreach (Component screen in screens)
                if (screen != null && screen.gameObject.activeInHierarchy && IsItemsPage(Read(screen))) return true;
            return false;
        }

        void Write(Component screen)
        {
            string current = Read(screen), last;
            if (written.TryGetValue(screen, out last) && ReferenceEquals(last, current)) return;
            written[screen] = current;
            if (!IsItemsPage(current)) return;

            List<string> lines = new List<string>();
            foreach (string line in current.Split('\n'))
                if (!Has(line, "IOBT") && !Has(line, "TO CALIBRATE")) lines.Add(line);
            string wanted = string.Join("\n", lines.ToArray()).TrimEnd()
                + "\n\nPRESS <color=yellow>OPTION 3</color> TO TOGGLE IOBT: " + (Settings.Enabled.Value ? "TRUE" : "FALSE")
                + "\n-PRESS <color=yellow>Q</color> TO CALIBRATE / <color=yellow>DELETE</color> TO RESET";
            if (wanted == current) return;

            written[screen] = wanted;
            TMP_Text tmp = screen as TMP_Text;
            if (tmp != null) tmp.text = wanted;
            else ((Text)screen).text = wanted;
        }

        void HookKeyboards()
        {
            if (hooked == 0)
            {
                foreach (MonoBehaviour behaviour in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
                    if (behaviour.gameObject.scene.IsValid()) Hook(behaviour);
                if (hooked == 0 && ++retries <= 5) hookAt = Time.time + 10f;
            }
            else
            {
                foreach (Scene scene in loadedScenes)
                {
                    if (!scene.isLoaded) continue;
                    foreach (GameObject root in scene.GetRootGameObjects())
                        foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                            Hook(behaviour);
                }
            }
            loadedScenes.Clear();
        }

        void Hook(MonoBehaviour behaviour)
        {
            if (behaviour == null || !behaviour.GetType().Name.Contains("KeyboardButton")) return;
            KeyboardListener listener = behaviour.GetComponent<KeyboardListener>();
            if (listener == null) listener = behaviour.gameObject.AddComponent<KeyboardListener>();
            listener.key = KeyOf(behaviour);
            hooked++;
        }

        static bool Wanted(string key)
        {
            return key == "option3" || key == "q" || key == "delete";
        }

        static string KeyOf(MonoBehaviour button)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            string[] members = { "characterString", "Binding" };
            for (Type type = button.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
            {
                foreach (string member in members)
                {
                    FieldInfo field = type.GetField(member, flags);
                    PropertyInfo property = field == null ? type.GetProperty(member, flags) : null;
                    object value = field != null ? field.GetValue(button)
                        : property != null ? property.GetValue(button, null) : null;
                    string key = value == null ? "" : value.ToString().ToLower();
                    if (Wanted(key)) return key;
                }
            }
            string label = button.name.ToLower().Replace(" ", "");
            return Wanted(label) ? label : "";
        }

        public static void Press(string key)
        {
            if (instance == null) return;
            if (screens.Count == 0) instance.scanAt = Time.time + 0.1f;
            if (!Wanted(key) || Time.time - lastPress < 0.4f || !OnItems()) return;
            lastPress = Time.time;
            if (key == "option3") Settings.Enabled.Value = !Settings.Enabled.Value;
            else if (key == "q") CalibrationScreen.Open();
            else BodyTracker.ResetCalibration();
            instance.written.Clear();
        }
    }

    class KeyboardListener : MonoBehaviour
    {
        public string key;

        void OnTriggerEnter(Collider other)
        {
            if (other.GetComponent("GorillaTriggerColliderHandIndicator") != null) ComputerMenu.Press(key);
        }
    }
}
