using System.Xml;
using UnityEngine;

namespace Warlander.Deedplanner.Domain
{
    internal static class PlacementFinishXml
    {
        public static PlacementFinish Read(XmlElement element)
        {
            return new PlacementFinish(element.GetAttribute("material"),
                ReadColor(element.GetAttribute("dye")), ReadColor(element.GetAttribute("dye2")));
        }

        public static void Write(XmlElement element, PlacementFinish finish)
        {
            if (finish.Material != null)
            {
                element.SetAttribute("material", finish.Material);
            }
            if (finish.Primary.HasValue)
            {
                element.SetAttribute("dye", FormatColor(finish.Primary.Value));
            }
            if (finish.Secondary.HasValue)
            {
                element.SetAttribute("dye2", FormatColor(finish.Secondary.Value));
            }
        }

        private static Color32? ReadColor(string text)
        {
            if ((text.Length == 6 || text.Length == 8) && ColorUtility.TryParseHtmlString("#" + text, out Color color))
            {
                return (Color32)color;
            }
            return null;
        }

        private static string FormatColor(Color32 color) =>
            color.a == byte.MaxValue ? ColorUtility.ToHtmlStringRGB(color) : ColorUtility.ToHtmlStringRGBA(color);
    }
}
