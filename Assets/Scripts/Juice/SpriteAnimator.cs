using System;
using UnityEngine;
using UnityEngine.UI;

namespace PirateBomb
{
    /// <summary>Lecteur d'animations image par image pour SpriteRenderer ou Image UI.</summary>
    public class SpriteAnimator : MonoBehaviour
    {
        public SpriteRenderer spriteRenderer;
        public Image image;
        public float speed = 1f;
        public bool unscaledTime;
        [Tooltip("Animation jouée automatiquement au démarrage (décor).")]
        public SpriteAnim autoPlay;
        [Tooltip("Décale le départ de l'animation (décor non synchronisé).")]
        public bool randomStart = true;

        SpriteAnim _current;
        float _t;
        int _frame;
        bool _done;

        public SpriteAnim Current => _current;
        public bool IsDone => _done;
        public int Frame => _frame;
        public event Action<SpriteAnim> Completed;

        void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (image == null) image = GetComponent<Image>();
        }

        void Start()
        {
            if (autoPlay == null || !autoPlay.IsValid || _current != null) return;
            Play(autoPlay, true);
            if (randomStart) _frame = UnityEngine.Random.Range(0, autoPlay.frames.Length);
        }

        public void Play(SpriteAnim anim, bool restart = false)
        {
            if (anim == null || !anim.IsValid) return;
            if (anim == _current && !restart && !_done) return;
            if (anim == _current && !restart && _done && !anim.loop) return;
            _current = anim;
            _t = 0f;
            _frame = 0;
            _done = false;
            Apply(anim.frames[0]);
        }

        public void Stop() { _current = null; }

        void Apply(Sprite s)
        {
            if (spriteRenderer != null) spriteRenderer.sprite = s;
            if (image != null) image.sprite = s;
        }

        void Update()
        {
            if (_current == null || _done) return;
            _t += (unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime) * speed * _current.fps;
            while (_t >= 1f)
            {
                _t -= 1f;
                _frame++;
                if (_frame >= _current.frames.Length)
                {
                    if (_current.loop) _frame = 0;
                    else
                    {
                        _frame = _current.frames.Length - 1;
                        _done = true;
                        Apply(_current.frames[_frame]);
                        Completed?.Invoke(_current);
                        return;
                    }
                }
            }
            Apply(_current.frames[_frame]);
        }
    }
}
