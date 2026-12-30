using UnityEngine;

namespace Yol
{
    /// "Lost Century" by SurrealEmber (https://lospec.com/palette-list/lost-century).
    /// Same swatches and tone steps as ArtSource/lib.py and UI/Theme.uss.
    /// Take every new colour from here so nothing drifts out of the palette.
    public static class Palette
    {
        public static readonly Color Sand = Hex(0xd1b187), Terra = Hex(0xc77b58), Rust = Hex(0xae5d40), Wine = Hex(0x79444a),
            Ink = Hex(0x4b3d44), Gold = Hex(0xba9158), Ochre = Hex(0x927441), Umber = Hex(0x4d4539),
            Olive = Hex(0x77743b), Moss = Hex(0xb3a555), Cream = Hex(0xd2c9a5), Sage = Hex(0x8caba1),
            Teal = Hex(0x4b726e), Plum = Hex(0x574852), Taupe = Hex(0x847875), Stone = Hex(0xab9b8e);

        /// One jacket and beanie colour per player slot.
        public static readonly Color[] Players = { Rust, Teal, Gold, Wine };

        static readonly Color Dark = new Color(Ink.r * .55f, Ink.g * .55f, Ink.b * .55f);
        static readonly Color Light = Color.Lerp(Hex(0xffffff), Cream, .55f);
        static readonly float[] Steps = { -.62f, -.42f, -.22f, 0, .18f, .36f, .54f, .72f };

        /// step: -3 (darkest) .. 4 (lightest)
        public static Color Tone(Color c, int step)
        {
            float f = Steps[Mathf.Clamp(step + 3, 0, 7)];
            return Color.Lerp(c, f < 0 ? Dark : Light, Mathf.Abs(f));
        }

        static Color Hex(int v) => new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
    }
}
