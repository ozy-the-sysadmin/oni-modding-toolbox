using PeterHan.PLib.UI;
using UnityEngine;

namespace OniKit.Ui
{
    /// <summary>
    /// The colours shared by the windows drawn in code: the game's own where the game has one (its dialog and button
    /// colours through PLib's copies in <see cref="PUITuning.Colors"/>, its modal veil, its trait colours), the rest named
    /// once here. Feature palettes keep only what one feature draws (layers, cards, the starmap).
    /// </summary>
    internal static class UiPalette
    {
        public static readonly Color Win = PUITuning.Colors.OptionsBackground;
        public static readonly Color Border = PUITuning.Colors.DialogBackground;

        /// <summary>The game's modal background (KModalScreen.MakeScreenModal).</summary>
        public static readonly Color Veil = new Color32(0, 0, 0, 160);

        public static readonly Color Blue = PUITuning.Colors.ButtonBlueStyle.inactiveColor;
        public static readonly Color BlueHover = PUITuning.Colors.ButtonBlueStyle.hoverColor;
        public static readonly Color BlueActive = PUITuning.Colors.ButtonBlueStyle.activeColor;
        public static readonly Color Pink = PUITuning.Colors.ButtonPinkStyle.inactiveColor;
        public static readonly Color PinkHover = PUITuning.Colors.ButtonPinkStyle.hoverColor;
        public static readonly Color PinkActive = PUITuning.Colors.ButtonPinkStyle.activeColor;
        public static readonly Color BlueDim = Hex(0x2a2d39);
        /// <summary>
        /// A disabled button's box: recedes below the enabled ones. The game's own disabled grey is lighter than its enabled
        /// blue, which in a column of steppers drew the eye to the buttons that do nothing.
        /// </summary>
        public static readonly Color Disabled = Hex(0x30333f);
        public static readonly Color Red = Hex(0x7d3535);
        public static readonly Color RedHover = Hex(0x974242);
        public static readonly Color RedActive = Hex(0xc45a5a);

        /// <summary>The pressed look of a toggle that is on (not pink: pink is the view's one primary action).</summary>
        public static readonly Color Selected = Hex(0x4a3346);
        public static readonly Color FlatHover = Hex(0x343849);
        public static readonly Color InlineHover = new Color(1f, 1f, 1f, 0.1f);

        public static readonly Color Toolbar = Hex(0x232631);
        public static readonly Color Footer = Hex(0x1b1d25);
        public static readonly Color Well = Hex(0x191b22);
        public static readonly Color MenuBack = Hex(0x262935);
        public static readonly Color Separator = Hex(0x3a3e4f);
        public static readonly Color FieldBorder = Hex(0x555a6b);

        public static readonly Color Text = PUITuning.Colors.UITextLight;
        public static readonly Color Soft = Hex(0xd8dbe6);
        public static readonly Color Dim = Hex(0xa7aab8);
        public static readonly Color Faint = Hex(0x6f7385);
        public static readonly Color Caption = Hex(0x9ea2b3);
        public static readonly Color Ok = Hex(0x52c079);
        public static readonly Color Warn = Hex(0xf2c94c);
        public static readonly Color Bad = Hex(0xf05b58);
        public static readonly Color DangerText = Hex(0xff9e9b);
        public static readonly Color Positive = Constants.POSITIVE_COLOR;
        public static readonly Color Negative = Constants.NEGATIVE_COLOR;

        /// <summary>Switch track when off, slider rail.</summary>
        public static readonly Color Track = Hex(0x454a5e);
        public static readonly Color Fill = Hex(0xd07aa5);
        public static readonly Color Knob = Hex(0xf2f3f7);
        public static readonly Color Notch = Hex(0xb8bccb);
        public static readonly Color Shade = new Color(0f, 0f, 0f, 0.45f);
        public static readonly Color SegOn = Hex(0xd3d6e2);
        public static readonly Color SegOnText = Hex(0x1d1f27);
        public static readonly Color SegOff = Hex(0x2f3342);
        public static readonly Color ScrollThumb = PUITuning.Colors.ScrollbarColors.normalColor;
        public static readonly Color ScrollTrack = new Color(1f, 1f, 1f, 0.06f);

        /// <summary>A colour from 0xRRGGBB.</summary>
        public static Color Hex(int rgb, float alpha = 1f)
        {
            return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, alpha);
        }

        public static Color WithAlpha(Color c, float a)
        {
            c.a = a;
            return c;
        }
    }
}
