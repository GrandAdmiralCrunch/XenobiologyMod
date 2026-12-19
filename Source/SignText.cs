using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    // Text on the Xenozoo's signs that is too long for its space is drawn smaller instead of being cut off with "...".
    // Called by ZooPanelPainter.Text in place of its truncation. Widths are in font units (glyphs at 64 px); k turns them
    // into canvas units, and a line of text is 73.6 * k tall (the mod's own numbers).
    public static class SignText
    {
        // lines: s as the mod wrapped it at full size. Returns the lines to draw; k, y and h change when the text shrinks.
        public static List<string> Fit(List<string> lines, string s, Font font, FontStyle style, float maxW, int maxLines, ref float k, ref float y, ref float h)
        {
            if (maxLines <= 1)
            {
                // one line: as small as it takes, and centered on the height it would have had at full size
                string one = lines.Count == 1 ? lines[0] : s.Replace('\n', ' ');
                float w = Width(one, font, style);
                if (w * k > maxW)
                {
                    float small = maxW / w;
                    y -= (k - small) * 73.6f * 0.5f;
                    k = small;
                }
                List<string> single = new List<string>();
                single.Add(one);
                return single;
            }
            if (lines.Count <= maxLines) return lines;
            // a paragraph: the largest size at which all of it fits the same block (smaller type also gets more lines into it)
            float block = maxLines * 73.6f * k * 1.001f;
            for (int i = 0; i < 80; i++)
            {
                k *= 0.98f;
                lines = Wrap(s, font, style, maxW / k);
                if (lines.Count * 73.6f * k <= block) break;
            }
            h = 73.6f * k;
            return lines;
        }

        static float Width(string s, Font font, FontStyle style)
        {
            float w = 0f;
            CharacterInfo ci;
            for (int i = 0; i < s.Length; i++)
                w += font.GetCharacterInfo(s[i], out ci, 64, style) ? ci.advance : 32f;
            return w;
        }

        static List<string> Wrap(string s, Font font, FontStyle style, float width)
        {
            List<string> lines = new List<string>();
            string[] paragraphs = s.Split('\n');
            for (int p = 0; p < paragraphs.Length; p++)
            {
                string line = "";
                string[] words = paragraphs[p].Split(' ');
                for (int i = 0; i < words.Length; i++)
                {
                    string longer = line.Length == 0 ? words[i] : line + " " + words[i];
                    if (line.Length > 0 && Width(longer, font, style) > width)
                    {
                        lines.Add(line);
                        line = words[i];
                    }
                    else line = longer;
                }
                lines.Add(line);
            }
            return lines;
        }
    }
}
