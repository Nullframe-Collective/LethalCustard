using UnityEngine;

namespace LethalCustard;

internal sealed class PixelText
{
    private static readonly Dictionary<char, string> Glyphs = new()
    {
        ['A'] = "01110100011000111111100011000110001", ['B'] = "11110100011000111110100011000111110",
        ['C'] = "01110100011000010000100001000101110", ['D'] = "11110100011000110001100011000111110",
        ['E'] = "11111100001000011110100001000011111", ['F'] = "11111100001000011110100001000010000",
        ['G'] = "01110100011000010111100011000101111", ['H'] = "10001100011000111111100011000110001",
        ['I'] = "01110001000010000100001000010001110", ['J'] = "00111000100001000010000101001001100",
        ['K'] = "10001100101010011000101001001010001", ['L'] = "10000100001000010000100001000011111",
        ['M'] = "10001110111010110101100011000110001", ['N'] = "10001100011100110101100111000110001",
        ['O'] = "01110100011000110001100011000101110", ['P'] = "11110100011000111110100001000010000",
        ['Q'] = "01110100011000110001101011001001101", ['R'] = "11110100011000111110101001001010001",
        ['S'] = "01111100001000001110000010000111110", ['T'] = "11111001000010000100001000010000100",
        ['U'] = "10001100011000110001100011000101110", ['V'] = "10001100011000110001100010101000100",
        ['W'] = "10001100011000110101101011010101010", ['X'] = "10001100010101000100010101000110001",
        ['Y'] = "10001100010101000100001000010000100", ['Z'] = "11111000010001000100010001000011111",
        ['0'] = "01110100011001110101110011000101110", ['1'] = "00100011000010000100001000010001110",
        ['2'] = "01110100010000100010001000100011111", ['3'] = "11111000100010000010000011000101110",
        ['4'] = "00010001100101010010111110001000010", ['5'] = "11111100001111000001000011000101110",
        ['6'] = "00110010001000011110100011000101110", ['7'] = "11111000010001000100010000100001000",
        ['8'] = "01110100011000101110100011000101110", ['9'] = "01110100011000101111000010001001100",
        ['$'] = "00100011111010001110001011111000100", ['/'] = "00001000100001000100010000100010000",
        [':'] = "00000011000110000000011000110000000", ['%'] = "11000110010001000100010001001100011",
        ['>'] = "01000001000001000001000100010001000", ['_'] = "00000000000000000000000000000011111",
        ['.'] = "00000000000000000000000000110001100", ['-'] = "00000000000000011111000000000000000",
        ['"'] = "01010010100000000000000000000000000", ['('] = "00010001000100001000010000010000010",
        [')'] = "01000001000001000010000100010001000", ['\''] = "00100001000000000000000000000000000",
        ['!'] = "00100001000010000100001000000000100", ['?'] = "01110100010000100010001000000000100",
        [','] = "00000000000000000000001100010001000", ['+'] = "00000001000010011111001000010000000"
    };

    private const string Cyrillic = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ";
    private static readonly string[] Roman =
    {
        "A", "B", "V", "G", "D", "E", "E", "ZH", "Z", "I", "Y", "K", "L", "M", "N", "O", "P", "R", "S", "T", "U", "F", "KH", "TS", "CH", "SH",
        "SCH", "", "Y", "", "E", "YU", "YA"
    };

    private readonly Color32[] _pixels;
    private string _last;

    internal PixelText(int width, int height)
    {
        Texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        _pixels = new Color32[width * height];
    }

    internal Texture2D Texture { get; }

    private static string Latin(string text)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        foreach (char raw in text.ToUpperInvariant())
        {
            int index = Cyrillic.IndexOf(raw);
            builder.Append(index >= 0 ? Roman[index] : Glyphs.ContainsKey(raw) || raw == ' ' ? raw.ToString() : "?");
        }

        return builder.ToString();
    }

    internal void Draw(string text, Color ink, Color paper, int scale = 1, int margin = 3)
    {
        string key = text + "|" + ink + "|" + paper + "|" + scale;
        if (key == _last)
        {
            return;
        }

        _last = key;
        int width = Texture.width;
        int height = Texture.height;
        Color32 fill = paper;
        Color32 pen = ink;
        for (int index = 0; index < _pixels.Length; index++)
        {
            _pixels[index] = fill;
        }

        int y = height - margin - 7 * scale;
        foreach (string line in (text ?? "").Split('\n'))
        {
            int x = margin;
            foreach (char raw in Latin(line).ToUpperInvariant())
            {
                if (x + 5 * scale > width)
                {
                    break;
                }

                if (Glyphs.TryGetValue(raw, out string glyph))
                {
                    for (int row = 0; row < 7; row++)
                    {
                        for (int column = 0; column < 5; column++)
                        {
                            if (glyph[row * 5 + column] != '1')
                            {
                                continue;
                            }

                            for (int dy = 0; dy < scale; dy++)
                            {
                                for (int dx = 0; dx < scale; dx++)
                                {
                                    int px = x + column * scale + dx;
                                    int py = y + (6 - row) * scale + dy;
                                    if (px >= 0 && px < width && py >= 0 && py < height)
                                    {
                                        _pixels[py * width + px] = pen;
                                    }
                                }
                            }
                        }
                    }
                }

                x += 6 * scale;
            }

            y -= 9 * scale;
            if (y < 0)
            {
                break;
            }
        }

        Texture.SetPixels32(_pixels);
        Texture.Apply(false);
    }
}
