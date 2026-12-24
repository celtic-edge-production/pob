using UnityEngine;
using UnityEngine.UI;

namespace PanicOnBoard
{
    /// <summary>Animates the results screen's XP bar, with level ups.</summary>
    public class XpBarAnimator : MonoBehaviour
    {
        RectTransform _fill;
        Text _label;
        float _width;
        int _level, _targetLevel;
        float _progress, _targetProgress;
        float _delay;
        string _format;

        public void Init(RectTransform fill, Text label, float from, XpResult res, float width, string format, float delay)
        {
            _fill = fill;
            _label = label;
            _width = width;
            _format = format;
            _delay = delay;
            _progress = from;
            _level = res.oldLevel;
            _targetLevel = res.newLevel;
            _targetProgress = Profile.LevelProgress(Profile.Data.xp);
        }

        void Update()
        {
            if (_fill == null) return;
            if ((_delay -= Time.unscaledDeltaTime) > 0) return;
            float goal = _level < _targetLevel ? 1f : _targetProgress;
            _progress = Mathf.MoveTowards(_progress, goal, Time.unscaledDeltaTime * 0.7f);
            if (_progress >= 1f && _level < _targetLevel)
            {
                _level++;
                _progress = 0f;
                AudioFx.Play(GameDatabase.I.sfx.scoreUp, 1f, 0f);
                _label.rectTransform.localScale = Vector3.one * 1.5f;
            }
            _fill.sizeDelta = new Vector2(_width * _progress, _fill.sizeDelta.y);
            _label.text = Loc.T(_format, _level);
            _label.rectTransform.localScale = Vector3.Lerp(_label.rectTransform.localScale, Vector3.one, Time.unscaledDeltaTime * 6f);
        }
    }
}
