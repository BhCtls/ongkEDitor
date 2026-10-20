namespace Ched.Core.Notes
{
    /// <summary>
    /// Tick / レーン / 幅を持つノートを表します。
    /// </summary>
    public interface INotePosition
    {
        /// <summary>
        /// ノートの位置を表すTickを取得します。
        /// </summary>
        int Tick { get; }

        /// <summary>
        /// ノートの配置されるレーン番号を取得します。
        /// </summary>
        int LaneIndex { get; }

        /// <summary>
        /// ノートのレーン幅を取得します。
        /// </summary>
        int Width { get; }
    }
}
