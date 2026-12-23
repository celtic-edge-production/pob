using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>Pooled 2D sounds + music (kept between scenes).</summary>
    public class AudioFx : MonoBehaviour
    {
        static AudioFx _instance;
        AudioSource[] _sources;
        AudioSource _music;
        int _next;
        float _musicPitchTarget = 1f;
        float _duck = 1f;
        float _level = 1f;

        static AudioFx Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("[Audio]");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<AudioFx>();
                    _instance.Init();
                }
                return _instance;
            }
        }

        void Init()
        {
            _sources = new AudioSource[24];
            for (int i = 0; i < _sources.Length; i++)
            {
                _sources[i] = gameObject.AddComponent<AudioSource>();
                _sources[i].playOnAwake = false;
            }
            _music = gameObject.AddComponent<AudioSource>();
            _music.loop = true;
            _music.playOnAwake = false;
        }

        public static void Play(AudioClip clip, float volume = 1f, float pitchVariance = 0.06f, float pitch = 1f)
        {
            if (clip == null) return;
            var a = Instance;
            var s = a._sources[a._next];
            a._next = (a._next + 1) % a._sources.Length;
            s.clip = clip;
            s.volume = volume * Profile.Data.sfxVolume;
            s.pitch = pitch * (1f + Random.Range(-pitchVariance, pitchVariance));
            s.Play();
        }

        public static void Music(AudioClip clip)
        {
            var a = Instance;
            if (clip == null || a._music.clip == clip && a._music.isPlaying) return;
            a._music.clip = clip;
            a._music.Play();
        }

        /// <summary>The music starts again from its beginning.</summary>
        public static void RestartMusic()
        {
            Instance._music.Stop();
            Instance._music.Play();
        }

        /// <summary>How loud the music is, times the player's own setting (the credits stop it and bring it back).</summary>
        public static float MusicLevel { get => Instance._level; set => Instance._level = Mathf.Clamp01(value); }

        public static void MusicPitch(float p) => Instance._musicPitchTarget = p;
        public static void Duck(float amount) => Instance._duck = Mathf.Min(Instance._duck, amount);

        void Update()
        {
            _duck = Mathf.MoveTowards(_duck, 1f, Time.unscaledDeltaTime * 0.8f);
            _music.volume = Profile.Data.musicVolume * 0.55f * _duck * _level;
            _music.pitch = Mathf.MoveTowards(_music.pitch, _musicPitchTarget * Mathf.Lerp(0.85f, 1f, Time.timeScale), Time.unscaledDeltaTime * 0.6f);
        }
    }
}
