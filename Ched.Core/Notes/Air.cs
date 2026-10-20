using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Notes
{
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class Air
    {
        [Newtonsoft.Json.JsonProperty]
        private IAirable parentNote;
        [Newtonsoft.Json.JsonProperty]
        private VerticalAirDirection verticalDirection;
        [Newtonsoft.Json.JsonProperty]
        private HorizontalAirDirection horizontalDirection;
        [Newtonsoft.Json.JsonProperty]
        private Color laneColor;
        [Newtonsoft.Json.JsonProperty]
        private string laneColorName;

        public IAirable ParentNote { get { return parentNote; } }

        public VerticalAirDirection VerticalDirection
        {
            get { return verticalDirection; }
            set { verticalDirection = value; }
        }

        public HorizontalAirDirection HorizontalDirection
        {
            get { return horizontalDirection; }
            set { horizontalDirection = value; }
        }

        /// <summary>
        /// 获取或设置 Air 的自定义颜色。
        /// </summary>
        public Color LaneColor
        {
            get { return laneColor; }
            set { laneColor = value; }
        }

        /// <summary>
        /// 获取或设置 Air 的自定义颜色名称（HTML 颜色代码，如 "#FF0000"）。
        /// </summary>
        public string LaneColorName
        {
            get { return laneColorName; }
            set { laneColorName = value; }
        }

        /// <summary>
        /// 从 HTML 颜色字符串设置颜色。
        /// </summary>
        /// <param name="colorStr">HTML 颜色字符串（如 "#FF0000"）。</param>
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

        public int Tick { get { return ParentNote.Tick; } }

        public int LaneIndex { get { return ParentNote.LaneIndex; } }

        public int Width { get { return ParentNote.Width; } }

        public Air(IAirable parent)
        {
            parentNote = parent;
        }

        public void Flip()
        {
            if (HorizontalDirection == HorizontalAirDirection.Center) return;
            HorizontalDirection = HorizontalDirection == HorizontalAirDirection.Left ? HorizontalAirDirection.Right : HorizontalAirDirection.Left;
        }
    }

    public interface IAirable
    {
        /// <summary>
        /// ノートの位置を表すTickを設定します。
        /// </summary>
        int Tick { get; }

        /// <summary>
        /// ノートの配置されるレーン番号を取得します。。
        /// </summary>
        int LaneIndex { get; }

        /// <summary>
        /// ノートのレーン幅を取得します。
        /// </summary>
        int Width { get; }
    }

    public enum VerticalAirDirection
    {
        Up,
        Down
    }

    public enum HorizontalAirDirection
    {
        Center,
        Left,
        Right
    }
}
