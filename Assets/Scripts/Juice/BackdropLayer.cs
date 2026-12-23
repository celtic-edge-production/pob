using UnityEngine;

namespace PanicOnBoard
{
    /// <summary>
    /// A plane of a map's distant scenery: it follows the camera a little, so that it seems far away (the farther, the more), and can be
    /// pushed by the wind. Only sideways: the horizon stays level with the tide.
    /// </summary>
    [DefaultExecutionOrder(100)] // after CameraRig, or the scenery would be one image late
    public class BackdropLayer : MonoBehaviour
    {
        [Tooltip("Part du mouvement de la caméra suivie : 0 = fixe dans le monde, 1 = infiniment loin.")]
        [Range(0f, 1f)] public float follow = 0.3f;
        [Tooltip("Vent (cases par seconde).")]
        public float wind;
        [Tooltip("Largeur du motif qui se répète (cases) ; 0 : pas de répétition.")]
        public float period;
        [Tooltip("Position de la caméra où le décor est à sa place d'origine.")]
        public float centreX;

        Vector3 _home;

        void Awake() => _home = transform.position;

        void LateUpdate()
        {
            var cam = CameraRig.Cam;
            float x = wind * Time.time + (cam != null ? (cam.transform.position.x - centreX) * follow : 0f);
            // a repeated picture never needs to move by more than one of its widths
            if (period > 0f) x = Mathf.Repeat(x + period * 0.5f, period) - period * 0.5f;
            transform.position = _home + new Vector3(x, 0f, 0f);
        }
    }
}
