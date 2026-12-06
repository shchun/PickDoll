using UnityEngine;
using UnityEngine.UI;

namespace PickDoll
{
    // A single settings entry keeps controls clear on narrow and unfolded screens.
    [DefaultExecutionOrder(250)]
    public sealed class AudioSettingsPanel : MonoBehaviour
    {
        public AudioClip music;
        public bool includeGameServices;
        public float MusicVolume { get; private set; }
        public float EffectsVolume { get; private set; }
        AudioSource source;
        AcquisitionFeedback feedback;
        RectTransform safe, panel, blocker;
        bool paused, focused = true;
        Text musicValue, effectsValue;
        const string Key = "PickDoll.audio.";
        bool isolatedPreferences;
        float memoryMusic = .35f, memoryEffects = .8f;
        public static bool PreferencesAreIsolated => WeekSeventeenCheckIsolation.Requested;

        void Start()
        {
            if (WeekSeventeenCheckIsolation.SuppressSceneStartup) return;
            if (WeekSeventeenCheckIsolation.ManualPlayRequested) includeGameServices = false;
            feedback = GetComponent<AcquisitionFeedback>();
            isolatedPreferences = WeekSeventeenCheckIsolation.Requested;
            MusicVolume = Mathf.Clamp01(isolatedPreferences ? memoryMusic : PlayerPrefs.GetFloat(Key + "music", .35f));
            EffectsVolume = Mathf.Clamp01(isolatedPreferences ? memoryEffects : PlayerPrefs.GetFloat(Key + "effects", .8f));
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false; source.loop = true; source.spatialBlend = 0; source.clip = music;
            safe = GameObject.Find("Safe Area").GetComponent<RectTransform>();
            foreach (var name in new[] { "Sound toggle", "Haptics toggle" })
                GameObject.Find(name)?.SetActive(false);
            var entry = Box("Audio settings", safe, new Vector2(0, 1), new Vector2(105, -129), new Vector2(170, 44));
            Button(entry, "SETTINGS", () => SetOpen(!panel.gameObject.activeSelf));
            blocker = Box("Settings backdrop", safe, Vector2.zero, Vector2.zero, Vector2.zero);
            blocker.anchorMin = Vector2.zero; blocker.anchorMax = Vector2.one; blocker.offsetMin = blocker.offsetMax = Vector2.zero;
            blocker.GetComponent<SoftPanel>().color = new Color(0, 0, 0, .5f);
            Button(blocker, "", () => SetOpen(false));
            float offset = includeGameServices ? 32 : 0;
            panel = Box("Audio settings panel", safe, new Vector2(.5f, .5f), Vector2.zero, new Vector2(620, PanelHeight));
            Label(panel, includeGameServices ? "SETTINGS" : "SOUND & VIBRATION", new Vector2(0, 140 + offset), new Vector2(550, 44), 28);
            musicValue = VolumeRow("Music", 62 + offset, MusicVolume, SetMusicVolume);
            effectsValue = VolumeRow("Effects", -10 + offset, EffectsVolume, SetEffectsVolume);
            var sound = Box("Master sound", panel, new Vector2(.5f, .5f), new Vector2(-140, -85 + offset), new Vector2(250, 48));
            var soundText = Button(sound, "", () => feedback.SetSound(!feedback.SoundEnabled));
            var haptic = Box("Vibration", panel, new Vector2(.5f, .5f), new Vector2(140, -85 + offset), new Vector2(250, 48));
            var hapticText = Button(haptic, "", () => feedback.SetHaptics(!feedback.HapticsEnabled));
            soundLabel = soundText; hapticLabel = hapticText;
            if (includeGameServices)
            {
                var games = Box("Play Games settings", panel, new Vector2(.5f, .5f), new Vector2(0, -119), new Vector2(360, 46));
                Button(games, "PLAY GAMES", () => { SetOpen(false); GetComponent<GameServicesPanel>()?.SetOpen(true); });
            }
            var close = Box("Close settings", panel, new Vector2(.5f, .5f), new Vector2(0, includeGameServices ? -189 : -145), new Vector2(250, 48));
            Button(close, "DONE", () => SetOpen(false));
            SetOpen(false); Refresh();
        }
        Text soundLabel, hapticLabel;
        float PanelHeight => includeGameServices ? 464 : 380;
        void SetOpen(bool open)
        {
            panel.gameObject.SetActive(open);
            blocker.gameObject.SetActive(open);
            if (open) { GetComponent<ClawCycle>().machine.ReleaseControls(); FindAnyObjectByType<AnalogJoystick>().CancelTouch(); blocker.SetAsLastSibling(); panel.SetAsLastSibling(); }
        }
        public void SetMusicVolume(float value) { MusicVolume = Mathf.Clamp01(value); Save(); }
        public void SetEffectsVolume(float value) { EffectsVolume = Mathf.Clamp01(value); Save(); }
        void Save() { if (isolatedPreferences) { memoryMusic = MusicVolume; memoryEffects = EffectsVolume; } else { PlayerPrefs.SetFloat(Key + "music", MusicVolume); PlayerPrefs.SetFloat(Key + "effects", EffectsVolume); PlayerPrefs.Save(); } Refresh(); }
        void Refresh()
        {
            if (musicValue) musicValue.text = $"Music  {MusicVolume:P0}";
            if (effectsValue) effectsValue.text = $"Effects  {EffectsVolume:P0}";
            if (soundLabel) soundLabel.text = feedback.SoundEnabled ? "SOUND ON" : "SOUND OFF";
            if (hapticLabel) hapticLabel.text = feedback.HapticsEnabled ? "VIBRATION ON" : "VIBRATION OFF";
        }
        void Update()
        {
            if (!source) return;
            panel.sizeDelta = new Vector2(Mathf.Min(620, safe.rect.width - 32), PanelHeight);
            panel.localScale = Vector3.one * Mathf.Min(1, (safe.rect.height - 24) / PanelHeight);
            bool audible = !paused && focused && feedback.SoundEnabled && MusicVolume > 0;
            source.volume = MusicVolume * .32f;
            if (audible && !source.isPlaying) { source.UnPause(); if (!source.isPlaying) source.Play(); }
            if (!audible && source.isPlaying) source.Pause();
            Refresh();
        }
        void OnApplicationPause(bool value) { paused = value; if (value && source) source.Pause(); }
        void OnApplicationFocus(bool value) { focused = value; if (!value && source) source.Pause(); }
        void OnDisable() { if (source) source.Stop(); }
        Text VolumeRow(string name, float y, float value, UnityEngine.Events.UnityAction<float> changed)
        {
            var label = Label(panel, name, new Vector2(-160, y), new Vector2(230, 42), 23);
            var track = Box(name + " volume", panel, new Vector2(.5f, .5f), new Vector2(125, y), new Vector2(270, 42));
            var slider = track.gameObject.AddComponent<Slider>();
            var handle = Box(name + " handle", track, new Vector2(.5f, .5f), Vector2.zero, new Vector2(30, 42));
            handle.GetComponent<SoftPanel>().color = new Color(.96f, .62f, .75f);
            slider.handleRect = handle; slider.targetGraphic = handle.GetComponent<SoftPanel>();
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.value = value; slider.onValueChanged.AddListener(changed); return label;
        }
        static RectTransform Box(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform), typeof(SoftPanel)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = anchor; rect.anchoredPosition = pos; rect.sizeDelta = size;
            var image = rect.GetComponent<SoftPanel>(); image.color = new Color(.25f, .12f, .22f, .98f); image.radius = 14; return rect;
        }
        static Text Label(Transform parent, string value, Vector2 pos, Vector2 size, int fontSize)
        {
            var rect = new GameObject(value, typeof(RectTransform), typeof(Text)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.anchoredPosition = pos; rect.sizeDelta = size;
            var text = rect.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.text = value;
            text.fontSize = fontSize; text.alignment = TextAnchor.MiddleCenter; text.color = new Color(1, .93f, .88f); text.raycastTarget = false; return text;
        }
        static Text Button(RectTransform rect, string value, UnityEngine.Events.UnityAction clicked)
        {
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = rect.GetComponent<SoftPanel>();
            button.navigation = new Navigation { mode = Navigation.Mode.None }; button.onClick.AddListener(clicked);
            return Label(rect, value, Vector2.zero, rect.sizeDelta, 20);
        }
    }
}
