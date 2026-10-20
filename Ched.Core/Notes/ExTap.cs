using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Notes
{
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class ExTap : Tap
    {
        [Newtonsoft.Json.JsonProperty]
        private ExTapType exTapType;

        /// <summary>
        /// 获取或设置 ExTap 的特效类型。
        /// </summary>
        public ExTapType ExTapType
        {
            get { return exTapType; }
            set { exTapType = value; }
        }
    }

    /// <summary>
    /// 定义 ExTap 的特效类型。
    /// U = 上, D = 下, C = 集中, L = 左, R = 右,
    /// A = 逆时针旋转, W = 顺时针旋转, I = 从内到外
    /// </summary>
    public enum ExTapType
    {
        Up,
        Down,
        Center,
        Left,
        Right,
        Counterclockwise,
        Clockwise,
        InsideOut
    }
}
