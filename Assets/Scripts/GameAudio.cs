using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Game Audio")]
    public sealed class GameAudio : MonoBehaviour
    {
        [System.Serializable]
        private struct Sound
        {
            public AudioClip clip;
            [Range(0f, 1f)] public float volume;
        }

        [Header("Music")]
        [SerializeField] private Sound menuMusic;
        [SerializeField] private Sound drivingMusic;
        [SerializeField] private Sound shopMusic;
        [SerializeField, Range(0f, 1f)] private float musicWhileTalking = 0.5f;
        [SerializeField, Min(0.1f)] private float musicFadeSpeed = 1f;

        [Header("Taxi")]
        [SerializeField] private Sound engineLoop;
        [SerializeField] private float engineIdlePitch = 0.8f;
        [SerializeField] private float engineFastPitch = 1.5f;
        [SerializeField] private Sound door;

        [Header("Talking")]
        [Tooltip("One is picked at random when a passenger gets in or an NPC says a line.")]
        [SerializeField] private Sound[] voices;
        [Tooltip("Played before the voice when a clown starts talking.")]
        [SerializeField] private Sound[] honks;
        [SerializeField, Min(0f)] private float talkSecondsPerLetter = 0.06f;

        [Header("Effects")]
        [SerializeField] private Sound button;
        [SerializeField] private Sound purchase;
        [SerializeField] private Sound call;
        [SerializeField] private Sound delivery;
        [SerializeField] private Sound sleep;

        private static GameAudio instance;
        private AudioSource music;
        private AudioSource engine;
        private AudioSource effects;
        private AudioSource voice;
        private float voiceEndTime;
        private bool wasOccupied;
        private bool hadPassenger;
        private bool wasShopOpen;
        private bool wasSleeping;
        private bool hadNotice;
        private bool buttonPressed;
        private decimal lastBalance;
        private int lastCallCount;
        private string lastSpokenLine;
        private float nextButtonScan;
        private readonly HashSet<Button> buttons = new HashSet<Button>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureInstance();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureInstance();

        private static void EnsureInstance()
        {
            if (instance != null || TaxiController.Instance == null)
                return;
            GameAudio prefab = Resources.Load<GameAudio>("GameAudio");
            if (prefab != null)
                Instantiate(prefab).name = prefab.name;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            music = CreateSource(true);
            engine = CreateSource(true);
            effects = CreateSource(false);
            effects.volume = 1f;
            voice = CreateSource(false);
            engine.clip = engineLoop.clip;
        }

        private void Start()
        {
            ReadState();
        }

        private AudioSource CreateSource(bool loop)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.volume = 0f;
            return source;
        }

        private void Update()
        {
            UpdateMusic();
            UpdateEngine();
            PlayEvents();
            UpdateVoice();
            ReadState();
            if (Time.unscaledTime >= nextButtonScan && (!GameMenu.IsPlaying || CityMap.IsOpen))
            {
                nextButtonScan = Time.unscaledTime + 0.25f;
                BindButtons();
            }
        }

        private void BindButtons()
        {
            buttons.RemoveWhere(button => button == null);
            foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include))
                if (buttons.Add(button))
                    button.onClick.AddListener(PlayButton);
        }

        private void PlayButton() => buttonPressed = true;

        private void Talk(string line, bool starting)
        {
            int letters = 0;
            foreach (char character in line)
                if (char.IsLetter(character))
                    letters++;
            float delay = 0f;
            if (starting && honks != null && honks.Length > 0)
            {
                Sound honk = honks[Random.Range(0, honks.Length)];
                Play(honk);
                if (honk.clip != null)
                    delay = honk.clip.length * 0.8f;
            }
            if (letters == 0 || voices == null || voices.Length == 0)
                return;
            Sound sound = voices[Random.Range(0, voices.Length)];
            voice.clip = sound.clip;
            voice.volume = sound.volume;
            voice.PlayDelayed(delay);
            voiceEndTime = Time.unscaledTime + delay + Mathf.Clamp(letters * talkSecondsPerLetter, 0.6f, 5f);
        }

        private void UpdateVoice()
        {
            if (!voice.isPlaying || Time.unscaledTime < voiceEndTime)
                return;
            voice.volume = Mathf.MoveTowards(voice.volume, 0f, 3f * Time.unscaledDeltaTime);
            if (voice.volume <= 0f)
                voice.Stop();
        }

        private static string SpokenLine
        {
            get
            {
                foreach (NpcInteraction npc in NpcInteraction.Active)
                    if (npc != null && npc.ConversationVisible)
                        return npc.ConversationLine;
                return TaxiController.Instance == null ? null : TaxiController.Instance.RideLine;
            }
        }

        private void UpdateMusic()
        {
            Sound wanted = GameMenu.IsShopOpen ? shopMusic : GameMenu.IsPlaying || HasStarted ? drivingMusic : menuMusic;
            bool switching = music.clip != wanted.clip;
            music.volume = Mathf.MoveTowards(music.volume, switching ? 0f : wanted.volume * (voice.isPlaying ? musicWhileTalking : 1f), musicFadeSpeed * Time.unscaledDeltaTime);
            if (!switching || music.volume > 0f)
                return;
            music.clip = wanted.clip;
            if (wanted.clip != null)
                music.Play();
        }

        private void UpdateEngine()
        {
            TaxiController taxi = TaxiController.Instance;
            bool running = engineLoop.clip != null && taxi != null && taxi.IsOccupied && GameMenu.IsPlaying && !DayNightSystem.IsResting;
            float speed = taxi == null ? 0f : Mathf.Clamp01(Mathf.Abs(taxi.Speed) / Mathf.Max(1f, taxi.CruiseSpeed));
            engine.pitch = Mathf.Lerp(engineIdlePitch, engineFastPitch, speed);
            engine.volume = Mathf.MoveTowards(engine.volume, running ? engineLoop.volume * Mathf.Lerp(0.5f, 1f, speed) : 0f, 2f * Time.unscaledDeltaTime);
            if (running && !engine.isPlaying)
                engine.Play();
            else if (!running && engine.isPlaying && engine.volume <= 0f)
                engine.Stop();
        }

        private void PlayEvents()
        {
            TaxiController taxi = TaxiController.Instance;
            if (taxi != null && taxi.IsOccupied != wasOccupied && !DayNightSystem.IsResting)
                Play(door);
            if (taxi != null && taxi.HasPassenger && !hadPassenger)
                Talk("Take me to the destination please", true);
            string line = SpokenLine;
            if (!string.IsNullOrEmpty(line) && line != lastSpokenLine)
                Talk(line, string.IsNullOrEmpty(lastSpokenLine));
            else if (string.IsNullOrEmpty(line) && !string.IsNullOrEmpty(lastSpokenLine))
                voiceEndTime = 0f;
            if (HasDeliveryNotice && !hadNotice)
                Play(delivery);
            if (DayNightSystem.IsResting && !wasSleeping)
                Play(sleep);
            else if (wasShopOpen && Balance < lastBalance)
                Play(purchase);
            else if (buttonPressed)
                Play(button);
            buttonPressed = false;
            if (GameMenu.IsPlaying && !DayNightSystem.IsResting && PassengerNpc.CallCount > lastCallCount)
                Play(call);
        }

        private void ReadState()
        {
            TaxiController taxi = TaxiController.Instance;
            wasOccupied = taxi != null && taxi.IsOccupied;
            hadPassenger = taxi != null && taxi.HasPassenger;
            wasShopOpen = GameMenu.IsShopOpen;
            wasSleeping = DayNightSystem.IsResting;
            hadNotice = HasDeliveryNotice;
            lastBalance = Balance;
            lastCallCount = PassengerNpc.CallCount;
            lastSpokenLine = SpokenLine;
        }

        private static bool HasStarted => DayNightSystem.Instance != null && DayNightSystem.Instance.HasStarted;
        private static bool HasDeliveryNotice => DeliveryManager.Instance != null && !string.IsNullOrEmpty(DeliveryManager.Instance.DeliveryNotice);
        private static decimal Balance => BalanceAccount.Instance == null ? 0m : BalanceAccount.Instance.Balance;

        private void Play(Sound sound)
        {
            if (sound.clip != null)
                effects.PlayOneShot(sound.clip, sound.volume);
        }

        private void OnDestroy()
        {
            foreach (Button button in buttons)
                if (button != null)
                    button.onClick.RemoveListener(PlayButton);
            if (instance == this)
                instance = null;
        }
    }
}
