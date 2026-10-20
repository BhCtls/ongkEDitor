using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core
{
    public static class Constants
    {
        /// <summary>
        /// ゲーム内で有効なレーン数（0〜23）。Ongeki は 24k。
        /// </summary>
        public static int LanesCount = 24;

        /// <summary>
        /// エディタ上で許可する最小レーンインデックス。
        /// </summary>
        public static int LaneMin = -6;

        /// <summary>
        /// エディタ上での拡張レーン総幅（-6〜29、合計36 = 6 + 24 + 6）。
        /// </summary>
        public static int LaneExtCount = 36;

        /// <summary>
        /// エディタ上での最大レーンインデックス（exclusive）。
        /// </summary>
        public static int LaneMaxExclusive => LaneMin + LaneExtCount; // = 30
    }
}
