using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Notes
{
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public abstract class ColorfulLongNoteBase : NoteBase
    {
        [Newtonsoft.Json.JsonProperty]
        private Color laneColor;
        [Newtonsoft.Json.JsonProperty]
        private string laneColorName;

        public Color LaneColor
        {
            get { return laneColor; }
            set { laneColor = value; }
        }

        public string LaneColorName
        {
            get { return laneColorName; }
            set { laneColorName = value; }
        }

        public void SetColorFromStr(string colorStr)
        {
            if (string.IsNullOrEmpty(colorStr)) return;
            try
            {
                // 优先尝试 HTML 颜色格式（#RRGGBB、命名颜色如 Red）
                laneColor = ColorTranslator.FromHtml(colorStr);
                laneColorName = colorStr;
            }
            catch
            {
                // 回退：尝试 UGC 显示名 → C2S 代码
                var fromDisplay = LaneColorHelper.FromDisplayName(colorStr);
                if (fromDisplay.HasValue)
                {
                    laneColor = fromDisplay.Value;
                    laneColorName = LaneColorHelper.ToDisplayName(fromDisplay);
                }
                else
                {
                    var fromC2s = LaneColorHelper.FromC2sCode(colorStr);
                    if (fromC2s.HasValue)
                    {
                        laneColor = fromC2s.Value;
                        laneColorName = LaneColorHelper.ToDisplayName(fromC2s);
                    }
                    else
                    {
                        laneColor = Color.Empty;
                        laneColorName = null;
                    }
                }
            }
        }
    }
}