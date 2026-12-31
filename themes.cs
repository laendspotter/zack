// themes für den ladescreen: farben, hintergrund, lichtpunkt, was hinterherfliegt und wie das banner aussieht
using System.Linq;
using System.Windows.Media;

public class IntroTheme
{
    public string Key, Name, Suffix, Head;  // suffix hinter "zack" und ums banner, head = form auf dem lichtpunkt
    public string[] Friends = new string[0]; // zeichen, die nachfliegen ("herz" = gemaltes herz)
    public Color Main, Top, Bottom, BannerA, BannerB, BannerText;
    public Color[] Colors = new Color[0];

    const string HeartData = "M50,88 C20,66 2,48 2,28 C2,12 14,2 28,2 C38,2 46,8 50,17 C54,8 62,2 72,2 C86,2 98,12 98,28 C98,48 80,66 50,88 Z";
    const string StarData = "M50,2 L62,36 L98,38 L69,60 L79,96 L50,75 L21,96 L31,60 L2,38 L38,36 Z";
    public static string Heart { get { return HeartData; } }

    static Color C(int rgb) { return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); }
    static Color[] List(params int[] rgb) { return rgb.Select(C).ToArray(); }

    static IntroTheme Make(string key, string name, int main, int top, int bottom, int bannerA, int bannerB, int text, string suffix, string head, string friends, params int[] colors)
    {
        return new IntroTheme
        {
            Key = key, Name = name, Main = C(main), Top = C(top), Bottom = C(bottom), BannerA = C(bannerA), BannerB = C(bannerB), BannerText = C(text),
            Suffix = suffix, Head = head, Friends = friends.Length == 0 ? new string[0] : friends.Split(' '), Colors = List(colors),
        };
    }

    public static readonly IntroTheme[] All =
    {
        Make("licht", "licht", 0x0A84FF, 0x060609, 0x12121A, 0x18181E, 0x18181E, 0xFFFFFF, "", null, ""),
        Make("suess", "süß \u2661", 0xFF7EBD, 0x2A0E22, 0x191033, 0x2E1528, 0x211A3C, 0xFFD6EA, "\u2661", HeartData, "herz \u2726 herz \u2726 herz", 0xFF7EBD, 0xC4A0FF, 0xFFB4D6, 0xA0D7FF, 0xFFD68C),
        Make("neon", "neon", 0x00F0FF, 0x0A0014, 0x2A0052, 0x14002A, 0x2A0052, 0x7DF9FF, "\u26A1", null, "\u25C6 \u25B2 \u25CF \u25C6 \u25B2", 0x00F0FF, 0xFF2BD6, 0xB6FF00, 0xFF2BD6, 0x00F0FF),
        Make("ozean", "ozean", 0x35C8FF, 0x02283F, 0x0A5C7A, 0x073A55, 0x0D5C78, 0xE4FBFF, "\u2248", null, "\u25CB \u25CF \u25CB \u25CB \u25CF", 0x9BE8FF, 0x35C8FF, 0xC9F6FF, 0x6FD3E8, 0x35C8FF),
        Make("sunset", "sunset", 0xFF7A3D, 0x17082E, 0x4A1830, 0x33101F, 0x2A0C2C, 0xFFC9A8, "\u2600", null, "\u2726 \u25CF \u2726 \u25CF \u2726", 0xFFD166, 0xFF7A3D, 0xFF5E86, 0xFFB07A, 0xC76BFF),
        Make("matrix", "matrix", 0x35FF6A, 0x000000, 0x031A08, 0x001204, 0x03220B, 0x7CFF9C, "_", null, "1 0 1 1 0", 0x35FF6A, 0x1FBF4C, 0x9CFFB8, 0x35FF6A, 0x1FBF4C),
        Make("weltraum", "weltraum", 0xB9A4FF, 0x03030A, 0x1A1140, 0x151033, 0x2A1C5E, 0xF1ECFF, "\u2605", StarData, "\u2605 \u2726 \u2727 \u2605 \u2726", 0xFFE9A8, 0xB9A4FF, 0xFFFFFF, 0x8FD0FF, 0xFFE9A8),
        Make("winter", "winter", 0xBFE3FF, 0x071527, 0x16344F, 0x10253C, 0x17324C, 0xE4F4FF, "\u2744", null, "\u2744 \u2745 \u2744 \u2746 \u2744", 0xFFFFFF, 0xCFE9FF, 0xFFFFFF, 0xA9D4F5, 0xFFFFFF),
    };

    public static IntroTheme Now { get { var key = Demo.Theme ?? Config.Get("intro-stil", "licht"); return All.FirstOrDefault(t => t.Key == key) ?? All[0]; } }
}
