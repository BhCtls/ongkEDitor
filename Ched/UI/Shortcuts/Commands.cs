using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.UI.Shortcuts
{
    public static class Commands
    {
        // MenuStrip
        public static string NewFile => "files.new";
        public static string OpenFile => "files.open";
        public static string Save => "files.save";
        public static string SaveAs => "files.saveAs";
        public static string ReExport => "files.reExport";
        public static string ExportChartImage => "files.exportChartImage";
        public static string ShowScoreBookProperties => "editor.action.showScoreBookProperties";
        public static string ShowShortcutSettings => "application.showShortcutSettings";

        public static string Undo => "editor.action.undo";
        public static string Redo => "editor.action.redo";

        public static string Cut => "editor.action.clipboardCut";
        public static string Copy => "editor.action.clipboardCopy";
        public static string Paste => "editor.action.clipboardPaste";
        public static string PasteFlip => "editor.action.clipboardPasteFlip";

        public static string SelectAll => "editor.action.selectAll";
        public static string SelectToBegin => "editor.action.selectToBegin";
        public static string SelectToEnd => "editor.action.selectToEnd";

        public static string FlipSelectedNotes => "editor.action.flipSelectedNotes";
        public static string RemoveSelectedNotes => "editor.action.removeSelectedNotes";
        public static string RemoveSelectedEvents => "editor.action.removeSelectedEvents";

        public static string SwitchScorePreviewMode => "editor.view.switchScorePreviewMode";

        public static string WidenLaneWidth => "editor.view.widenLaneWidth";
        public static string NarrowLaneWidth => "editor.view.narrowLaneWidth";

        public static string InsertBpmChange => "editor.action.insertBpmChange";
        public static string InsertTimeSignatureChange => "editor.action.insertTimeSignatureChange";
        public static string InsertHighSpeedChange => "editor.action.insertHighSpeedChange";
        public static string InsertBossWave => "editor.action.insertBossWave";

        public static string PlayPreview => "editor.view.playPreview";
        public static string PlayPreviewKeepPosition => "editor.view.playPreviewKeepPosition";

        public static string ShowHelp => "application.showHelp";

        // ToolStrip
        public static string SelectPen => "editor.selectPen";
        public static string SelectSelection => "editor.selectSelection";
        public static string SelectEraser => "editor.selectEraser";

        public static string ZoomIn => "editor.view.zoomIn";
        public static string ZoomOut => "editor.view.zoomOut";

        public static string SelectTap => "editor.selectTap";
        public static string SelectExTap => "editor.selectExTap";
        public static string SelectHold => "editor.selectHold";
        public static string SelectSlide => "editor.selectSlide";
        public static string SelectSlideCurve => "editor.selectSlideCurve";
        public static string SelectSlideRgb => "editor.selectSlideRgb";
        public static string SelectSlideStep => "editor.selectSlideStep";
        public static string SelectFlick => "editor.selectFlick";
        public static string C2SCheck => "editor.c2sCheck";
        public static string SaveAsC2s => "files.saveAsC2s";
        public static string SelectDamage => "editor.selectDamage";
        public static string SelectBullet => "editor.selectBullet";
        public static string SelectExTool => "editor.selectExTool";
        public static string ToggleExSelection => "editor.action.toggleExSelection";
        public static string SelectCrush => "editor.selectCrush";
        public static string SelectSla => "editor.selectSla";
        public static string SelectLineChip => "editor.selectLineChip";
        public static string SelectLineLong => "editor.selectLineLong";
        public static string SelectLine => "editor.selectLine";
        public static string SelectHoldKey3 => "editor.selectHoldKey3";
        public static string SelectHoldKey4 => "editor.selectHoldKey4";
        public static string SelectHoldKey5 => "editor.selectHoldKey5";
        public static string SelectHoldKey6 => "editor.selectHoldKey6";
        public static string SelectSlideField => "editor.selectSlideField";
        public static string SelectBeam => "editor.selectBeam";
    }
}
