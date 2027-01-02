using Unity.Mathematics;
using UnityEngine;

namespace Yol
{
    /// A post with boards that point to places. They are written on while playing, since every country has other names.
    public class Signpost : MonoBehaviour
    {
        /// From the top down. Each points along its own -X.
        public Transform[] Arms;
        /// Two for each arm, one for each side of the board.
        public TextMesh[] Names;
        public Font Font;
        public Material Letters;

        const float Room = 1.32f, Tall = .19f; // metres on a board: for a name, and the tallest a letter gets
        int used;
        bool stands;

        /// The ground under it may come later than the post.
        void FixedUpdate()
        {
            var own = GetComponent<Collider>();
            own.enabled = false;
            if (Physics.Raycast(transform.position + Vector3.up * 15, Vector3.down, out var hit, 30, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
            {
                transform.position = hit.point;
                stands = true;
            }
            own.enabled = true;
            enabled = !stands;
        }

        public void Clear()
        {
            used = 0;
            foreach (var a in Arms) a.gameObject.SetActive(false);
        }

        public void Point(string name, float2 to)
        {
            if (used >= Arms.Length) return;
            Arms[used].gameObject.SetActive(true);
            Arms[used].localRotation = Quaternion.Euler(0, Mathf.Atan2(to.y, -to.x) * Mathf.Rad2Deg, 0);
            string text = name.ToUpper(ItemInfo.Turkish);
            for (int side = 0; side < 2; side++)
            {
                var t = Names[used * 2 + side];
                t.text = text;
                t.characterSize = Mathf.Min(Tall, Room / (.66f * text.Length)) * 10 / t.fontSize;
                t.GetComponent<Renderer>().sharedMaterial = Board.InkFor(Letters, Font);
            }
            used++;
        }
    }
}
