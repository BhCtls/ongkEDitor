using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Notes
{
    /// <summary>
    /// Ongeki 的 FLICK。宽度固定为 1，带左右方向。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class Flick : TappableBase
    {
        [Newtonsoft.Json.JsonProperty]
        private FlickDirection direction = FlickDirection.Left;

        /// <summary>拨动方向。</summary>
        public FlickDirection Direction
        {
            get { return direction; }
            set { direction = value; }
        }

        /// <summary>左右方向互换（镜像用）。</summary>
        public void FlipDirection()
        {
            direction = direction == FlickDirection.Left ? FlickDirection.Right : FlickDirection.Left;
        }
    }

    public enum FlickDirection
    {
        Left,
        Right
    }
}
