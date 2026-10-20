using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core
{
    /// <summary>
    /// 贝塞尔曲线插值的工具方法。
    /// </summary>
    public static class BezierUtils
    {
        /// <summary>
        /// 二次贝塞尔插值（ched331 CalculateBezierPoints 兼容）。
        /// 输入恰好 3 个点 (laneIndex, tick)，使用伯恩斯坦基
        /// C(2,k) * t^k * (1-t)^(2-k), 系数 [1,2,1]。
        /// subdivisions = 10000，产生 10001 个点。
        /// </summary>
        public static List<Tuple<double, double>> CalculateQuadraticBezierPoints(List<Tuple<int, int>> CoordinateList)
        {
            var CombiList = new List<int> { 1, 2, 1 };
            var ResultList = new List<Tuple<double, double>>();

            for (double i = 0.0; i < 10001.0; i += 1.0)
            {
                double t = i / 10000.0;
                double x = 0.0;
                double y = 0.0;

                var TPowerList = new List<double> { 1.0, t, t * t };
                var UPowerList = new List<double> { (1 - t) * (1 - t), (1 - t), 1.0 };

                var CoeffiList = new List<double>();
                for (int j = 0; j < 3; j++)
                {
                    CoeffiList.Add(CombiList[j] * TPowerList[j] * UPowerList[j]);
                }

                for (int k = 0; k < 3; k++)
                {
                    x += CoeffiList[k] * CoordinateList[k].Item1;
                    y += CoeffiList[k] * CoordinateList[k].Item2;
                }

                ResultList.Add(Tuple.Create(x, y));
            }

            return ResultList;
        }
    }
}
