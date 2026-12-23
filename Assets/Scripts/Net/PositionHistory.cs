using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// Where something was lately, on the server clock: lets the server judge a contact as a client saw it
    /// (each client sees the others a little in the past) instead of as the server sees it now.
    /// A ring buffer filled every physics step; samples between two records are interpolated.
    /// </summary>
    public class PositionHistory
    {
        readonly Vector2[] _positions;
        readonly double[] _times;
        int _head = -1;
        int _count;

        public PositionHistory(int size)
        {
            _positions = new Vector2[size];
            _times = new double[size];
        }

        public void Clear()
        {
            _head = -1;
            _count = 0;
        }

        public void Record(double time, Vector2 position)
        {
            _head = (_head + 1) % _positions.Length;
            _positions[_head] = position;
            _times[_head] = time;
            if (_count < _positions.Length) _count++;
        }

        /// <summary>The position at <paramref name="time"/>: interpolated between records, clamped to the oldest
        /// and newest ones. <paramref name="fallback"/> when nothing is recorded yet.</summary>
        public Vector2 At(double time, Vector2 fallback)
        {
            if (_count == 0) return fallback;

            int newer = _head;
            for (int n = 0; n < _count; n++)
            {
                int i = (_head - n + _positions.Length) % _positions.Length;
                if (_times[i] <= time)
                {
                    if (i == newer) return _positions[i];
                    double span = _times[newer] - _times[i];
                    float t = span > 1e-6 ? (float)((time - _times[i]) / span) : 1f;
                    return Vector2.Lerp(_positions[i], _positions[newer], t);
                }
                newer = i;
            }
            return _positions[newer]; // older than the whole history: the oldest record
        }

        /// <summary>Closest distance between <paramref name="point"/> and the records since <paramref name="since"/>
        /// (infinity if there is none).</summary>
        public float MinDistance(Vector2 point, double since)
        {
            float best = float.PositiveInfinity;
            for (int n = 0; n < _count; n++)
            {
                int i = (_head - n + _positions.Length) % _positions.Length;
                if (_times[i] < since) break;
                best = Mathf.Min(best, Vector2.Distance(point, _positions[i]));
            }
            return best;
        }

        /// <summary>Average velocity over the last <paramref name="window"/> seconds (zero if unknown).</summary>
        public Vector2 Velocity(double now, float window)
        {
            if (_count < 2 || window <= 0f) return Vector2.zero;
            Vector2 then = At(now - window, _positions[_head]);
            return (_positions[_head] - then) / window;
        }
    }
}