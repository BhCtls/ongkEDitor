using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

using Ched.Core;
using Ched.Core.Notes;
using Ched.Configuration;
using Ched.Localization;
using Ched.Networking;
using Ched.Plugins;
using Ched.UI.Operations;
using Ched.UI.Shortcuts;

namespace Ched.UI
{
    /// <summary>
    /// 主菜单栏的构建。
    /// </summary>
    public partial class MainForm : Form
    {
        private MenuStrip CreateMainMenu(NoteView noteView)
        {
            var shortcutItemBuilder = new ToolStripMenuItemBuilder(ShortcutManager);

            var importPluginItems = PluginManager.ScoreBookImportPlugins.Select(p => new ToolStripMenuItem(p.DisplayName, null, (s, e) =>
            {
                if (!ConfirmDiscardChanges()) return;
                if (!TrySelectOpeningFile(p.FileFilter, out string path)) return;

                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read))
                {
                    var args = new ScoreBookImportPluginArgs(stream, path);
                    HandleImport(p, args);
                }
            })).ToArray();

            var exportPluginItems = PluginManager.ScoreBookExportPlugins.Select(p => new ToolStripMenuItem(p.DisplayName, null, (s, e) =>
            {
                ExportAs(p);
            })).ToArray();

            var bookPropertiesMenuItem = shortcutItemBuilder.BuildItem(Commands.ShowScoreBookProperties, MainFormStrings.BookProperty);

            var fileMenuItems = new ToolStripItem[]
            {
                shortcutItemBuilder.BuildItem(Commands.NewFile, MainFormStrings.NewFile + "(&N)"),
                shortcutItemBuilder.BuildItem(Commands.OpenFile, MainFormStrings.OpenFile + "(&O)"),
                shortcutItemBuilder.BuildItem(Commands.Save, MainFormStrings.SaveFile + "(&S)"),
                shortcutItemBuilder.BuildItem(Commands.SaveAs, MainFormStrings.SaveAs + "(&A)"),
                new ToolStripSeparator(),
                new ToolStripMenuItem(MainFormStrings.Import, null, importPluginItems) { Enabled = importPluginItems.Length > 0 },
                new ToolStripMenuItem(MainFormStrings.Export, null, exportPluginItems) { Enabled = exportPluginItems.Length > 0 },
                new ToolStripSeparator(),
                bookPropertiesMenuItem,
                new ToolStripSeparator(),
                shortcutItemBuilder.BuildItem(Commands.ShowShortcutSettings, MainFormStrings.KeyboardShortcuts),
                new ToolStripSeparator(),
                new ToolStripMenuItem(MainFormStrings.Exit + "(&X)", null, (s, e) => this.Close())
            };

            var undoItem = shortcutItemBuilder.BuildItem(Commands.Undo, MainFormStrings.Undo);
            undoItem.Enabled = false;

            var redoItem = shortcutItemBuilder.BuildItem(Commands.Redo, MainFormStrings.Redo);
            redoItem.Enabled = false;

            var cutItem = shortcutItemBuilder.BuildItem(Commands.Cut, MainFormStrings.Cut);
            var copyItem = shortcutItemBuilder.BuildItem(Commands.Copy, MainFormStrings.Copy);
            var pasteItem = shortcutItemBuilder.BuildItem(Commands.Paste, MainFormStrings.Paste);
            var pasteFlippedItem = shortcutItemBuilder.BuildItem(Commands.PasteFlip, MainFormStrings.PasteFlipped);

            var selectAllItem = shortcutItemBuilder.BuildItem(Commands.SelectAll, MainFormStrings.SelectAll);
            var selectToEndItem = shortcutItemBuilder.BuildItem(Commands.SelectToEnd, MainFormStrings.SelectToEnd);
            var selectoToBeginningItem = shortcutItemBuilder.BuildItem(Commands.SelectToBegin, MainFormStrings.SelectToBeginning);

            var flipSelectedNotesItem = shortcutItemBuilder.BuildItem(Commands.FlipSelectedNotes, MainFormStrings.FlipSelectedNotes);
            var toggleExSelectionItem = shortcutItemBuilder.BuildItem(Commands.ToggleExSelection, "EX化选区");
            var removeSelectedNotesItem = shortcutItemBuilder.BuildItem(Commands.RemoveSelectedNotes, MainFormStrings.RemoveSelectedNotes);
            var removeEventsItem = shortcutItemBuilder.BuildItem(Commands.RemoveSelectedEvents, MainFormStrings.RemoveEvents);

            var allowOutOfBoundsItem = CreateSettingToggle(MainFormStrings.AllowOutOfBoundsSelection,
                () => ApplicationSettings.Default.AllowOutOfBoundsSelection,
                value =>
                {
                    NoteView.AllowOutOfBoundsSelection = value;
                    ApplicationSettings.Default.AllowOutOfBoundsSelection = value;
                });

            var handFilterItem = CreateSettingToggle(MainFormStrings.FilterOperationsByHand,
                () => ApplicationSettings.Default.FilterOperationsByHand,
                value =>
                {
                    NoteView.FilterOperationsByHand = value;
                    ApplicationSettings.Default.FilterOperationsByHand = value;
                });
            handFilterItem.ToolTipText = MainFormStrings.FilterOperationsByHandTip;

            // 主菜单与右键属性菜单共用：一次运行一步撤销，异常统一处理
            // contextSlides：右键菜单的目标 Slide，插件据此只处理这几条；主菜单为 null（按选区处理）
            // contextDamages：右键菜单的目标 Damage（子弹类插件），同上
            void runScorePlugin(IScorePlugin p, SelectionRange range, IList<Slide> contextSlides = null, IList<Damage> contextDamages = null)
            {
                CommitChanges();
                var contextSlideIndices = contextSlides?.Select(s => ScoreBook.Score.Notes.Slides.IndexOf(s)).Where(i => i >= 0).ToList();
                var contextDamageIndices = contextDamages?.Select(d => ScoreBook.Score.Notes.Damages.IndexOf(d)).Where(i => i >= 0).ToList();
                void updateScore(Score newScore)
                {
                    var op = new UpdateScoreOperation(ScoreBook.Score, newScore, score =>
                    {
                        ScoreBook.Score = score;
                        noteView.UpdateScore(score);
                    });
                    OperationManager.InvokeAndPush(op);
                }

                try
                {
                    p.Run(new ScorePluginArgs(() => ScoreBook.Score.Clone(), range, noteView.CurrentTick, noteView.QuantizeTick, updateScore)
                    {
                        ContextSlideIndices = contextSlideIndices,
                        ContextDamageIndices = contextDamageIndices
                    });
                }
                catch (Exception ex)
                {
                    Program.DumpExceptionTo(ex, "plugin_exception.json");
                    MessageBox.Show(this, ErrorStrings.PluginException, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            ToolStripMenuItem buildScorePluginItem(IScorePlugin p) => new ToolStripMenuItem(p.DisplayName, null, (s, e) => runScorePlugin(p, noteView.SelectedRange));

            noteView.ContextPlugins = PluginManager.ScorePlugins.Where(p => ScorePluginCategories.GetContextTarget(p) != SlideProcessingTarget.None).ToList();
            noteView.RunContextPlugin = runScorePlugin;

            // 蓝条处理类插件数量较多，收进二级菜单，其余插件仍留在插件菜单顶层。
            var slidePluginItems = PluginManager.ScorePlugins.Where(ScorePluginCategories.IsSlideProcessing).Select(buildScorePluginItem).ToArray();
            var otherPluginItems = PluginManager.ScorePlugins.Where(p => !ScorePluginCategories.IsSlideProcessing(p)).Select(buildScorePluginItem).ToArray();
            var pluginItems = (slidePluginItems.Length == 0
                ? otherPluginItems.Cast<ToolStripItem>()
                : new ToolStripItem[] { new ToolStripMenuItem(PluginStrings.SlideProcessingCategory, null, slidePluginItems) }.Concat(otherPluginItems))
                .ToArray();
            var pluginItem = new ToolStripMenuItem(MainFormStrings.Plugin, null, pluginItems) { Enabled = pluginItems.Length > 0 };

            var editMenuItems = new ToolStripItem[]
            {
                undoItem, redoItem, new ToolStripSeparator(),
                cutItem, copyItem, pasteItem, pasteFlippedItem, new ToolStripSeparator(),
                selectAllItem, selectToEndItem, selectoToBeginningItem, new ToolStripSeparator(),
                flipSelectedNotesItem, toggleExSelectionItem, removeSelectedNotesItem, removeEventsItem, new ToolStripSeparator(),
                allowOutOfBoundsItem, handFilterItem, new ToolStripSeparator(),
                pluginItem
            };

            var originalTapWidthItem = CreateSettingToggle(MainFormStrings.OriginalTapWidth,
                () => noteView.OriginalTapWidth,
                value =>
                {
                    noteView.OriginalTapWidth = value;
                    ApplicationSettings.Default.UseOriginalTapWidth = value;
                });
            originalTapWidthItem.ToolTipText = "开启后，CHIP / LONG 的图形宽度变为左右 ±1.5 格，LONG 身体与头同宽（同原版）。\n只改变绘制，不改变点击范围；导出图片同样跟随。";
            var exportChartImageItem = shortcutItemBuilder.BuildItem(Commands.ExportChartImage, MainFormStrings.ExportChartImage);

            var widenLaneWidthMenuItem = shortcutItemBuilder.BuildItem(Commands.WidenLaneWidth, MainFormStrings.WidenLaneWidth);
            var narrowLaneWidthMenuItem = shortcutItemBuilder.BuildItem(Commands.NarrowLaneWidth, MainFormStrings.NarrowLaneWidth);

            NoteView.UnitLaneWidthChanged += (s, e) =>
            {
                widenLaneWidthMenuItem.Enabled = CanWidenLaneWidth;
                narrowLaneWidthMenuItem.Enabled = CanNarrowLaneWidth;
            };

            var hideJointsItem = CreateSettingToggle("不绘制中继点与DAMAGE",
                () => noteView.HideSlideJointsAndDamages,
                value => noteView.HideSlideJointsAndDamages = value);
            hideJointsItem.ToolTipText = "开启后，Slide 的中继点（终点除外）与 DAMAGE 不再绘制，也不能用鼠标编辑。\nSlide 本体与 BULLET 照常绘制。";

            var viewMenuItems = new ToolStripItem[]
            {
                exportChartImageItem,
                new ToolStripSeparator(),
                widenLaneWidthMenuItem, narrowLaneWidthMenuItem,
                new ToolStripSeparator(),
                hideJointsItem, originalTapWidthItem
            };


            var insertBpmItem = shortcutItemBuilder.BuildItem(Commands.InsertBpmChange, "BPM");
            var insertHighSpeedItem = shortcutItemBuilder.BuildItem(Commands.InsertHighSpeedChange, MainFormStrings.HighSpeed);
            var insertTimeSignatureItem = shortcutItemBuilder.BuildItem(Commands.InsertTimeSignatureChange, MainFormStrings.TimeSignature);
            var insertBossWaveItem = shortcutItemBuilder.BuildItem(Commands.InsertBossWave, "BOSS WAVE");

            // 模板以选区创建，并在 CurrentTick 插入。
            var insertTemplateMenu = new ToolStripMenuItem(MainFormStrings.InsertTemplate);
            insertTemplateMenu.DropDownOpening += (s, e) => RebuildSubtemplates(insertTemplateMenu);
            RebuildSubtemplates(insertTemplateMenu);

            var insertMenuItems = new ToolStripItem[]
            {
                insertBpmItem,
                insertHighSpeedItem,
                insertTimeSignatureItem,
                insertBossWaveItem,
                insertTemplateMenu
            };

            void RebuildSubtemplates(ToolStripMenuItem owner)
            {
                owner.DropDownItems.Clear();
                var templates = NoteTemplateStore.Load();
                foreach (var t in templates)
                {
                    var templateName = t.Name;
                    owner.DropDownItems.Add(new ToolStripMenuItem(templateName, null, (s, e) => InsertTemplate(templateName)));
                }
                owner.DropDownItems.Add(new ToolStripSeparator());
                owner.DropDownItems.Add(new ToolStripMenuItem(MainFormStrings.NewTemplate, null, (s, e) => AddTemplate(owner)));
            }

            void InsertTemplate(string name)
            {
                try
                {
                    var template = NoteTemplateStore.Load().FirstOrDefault(p => p.Name == name);
                    if (template == null) return;
                    var fragment = NoteTemplateStore.ParseFragment(template.Json);
                    noteView.InsertFragmentAtCurrent(fragment);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, MainFormStrings.TemplateInsertFailed + ex.Message, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            void AddTemplate(ToolStripMenuItem owner)
            {
                var selected = noteView.GetSelectedNotesForApi();
                if (!HasAnyNote(selected))
                {
                    MessageBox.Show(this, MainFormStrings.NoNotesForTemplate, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                try
                {
                    var json = SelectionApiSerializer.SerializeFragment(selected);
                    var existingNames = new HashSet<string>(NoteTemplateStore.Load().Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
                    string suggestedName = MainFormStrings.DefaultTemplateName;
                    for (int suffix = 2; existingNames.Contains(suggestedName); suffix++)
                        suggestedName = MainFormStrings.DefaultTemplateName + suffix;

                    bool prompted = EditorDialogUi.TryPromptText(this, MainFormStrings.NewTemplateTitle, MainFormStrings.TemplateName, suggestedName, out string name, text =>
                    {
                        if (string.IsNullOrWhiteSpace(text)) return MainFormStrings.TemplateNameRequired;
                        if (existingNames.Contains(text.Trim())) return MainFormStrings.TemplateNameExists;
                        return null;
                    });
                    if (!prompted) return;

                    name = name.Trim();
                    NoteTemplateStore.Add(new NoteTemplate(name, json));
                    RebuildSubtemplates(owner);
                    MessageBox.Show(this, MainFormStrings.TemplateSaved + name, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, MainFormStrings.TemplateSaveFailed + ex.Message, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            var playItem = shortcutItemBuilder.BuildItem(Commands.PlayPreview, MainFormStrings.Play);

            var stopItem = new ToolStripMenuItem(MainFormStrings.Stop, null, (s, e) => StopPreview(true));

            var slowDownPreviewItem = CreateSettingToggle(MainFormStrings.SlowDownPreview,
                () => ApplicationSettings.Default.IsSlowDownPreviewEnabled,
                value => ApplicationSettings.Default.IsSlowDownPreviewEnabled = value);

            var isAbortAtLastNoteItem = CreateSettingToggle(MainFormStrings.AbortAtLastNote,
                () => ApplicationSettings.Default.IsPreviewAbortAtLastNote,
                value =>
                {
                    PreviewManager.IsStopAtLastNote = value;
                    ApplicationSettings.Default.IsPreviewAbortAtLastNote = value;
                });
            PreviewManager.Started += (s, e) => isAbortAtLastNoteItem.Enabled = false;
            PreviewManager.Finished += (s, e) => isAbortAtLastNoteItem.Enabled = true;

            var playMenuItems = new ToolStripItem[]
            {
                playItem, stopItem, new ToolStripSeparator(),
                slowDownPreviewItem, isAbortAtLastNoteItem
            };

            var networkInterfaceItem = new ToolStripMenuItem(MainFormStrings.NetworkInterfaceExperimental, null, (s, e) =>
            {
                var item = s as ToolStripMenuItem;
                if (item.Checked)
                {
                    NoteApiServer.Stop();
                    item.Checked = false;
                    return;
                }

                try
                {
                    NoteApiServer.Start();
                    item.Checked = true;
                    System.Diagnostics.Process.Start(NoteApiServer.Address);
                }
                catch (Exception ex)
                {
                    NoteApiServer.Stop();
                    item.Checked = false;
                    MessageBox.Show(this,
                        MainFormStrings.NetworkInterfaceStartFailed + Environment.NewLine + ex.Message,
                        Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            });

            var helpMenuItems = new ToolStripItem[]
            {
                shortcutItemBuilder.BuildItem(Commands.ShowHelp, MainFormStrings.Help),
                networkInterfaceItem,
                CreateSettingToggle(MainFormStrings.SelectionTips,
                    () => ApplicationSettings.Default.ShowSelectionTips,
                    value =>
                    {
                        ApplicationSettings.Default.ShowSelectionTips = value;
                        if (!value) HideSelectionTip();
                    }),
                CreateOngekiCheckPreferenceMenu(),
                new ToolStripMenuItem(MainFormStrings.VersionInfo, null, (s, e) =>
                {
                    using (var form = new VersionInfoForm()) form.ShowDialog(this);
                })
            };

            OperationManager.OperationHistoryChanged += (s, e) =>
            {
                redoItem.Enabled = OperationManager.CanRedo;
                undoItem.Enabled = OperationManager.CanUndo;
            };

            var menu = new MenuStrip()
            {
                BackColor = Color.White,
                RenderMode = ToolStripRenderMode.Professional
            };
            menu.Items.AddRange(new ToolStripItem[]
            {
                new ToolStripMenuItem(MainFormStrings.FileMenu, null, fileMenuItems),
                new ToolStripMenuItem(MainFormStrings.EditMenu, null, editMenuItems),
                new ToolStripMenuItem(MainFormStrings.ViewMenu, null, viewMenuItems),
                new ToolStripMenuItem(MainFormStrings.InsertMenu, null, insertMenuItems),
                // 需要在PreviewManager初始化后才能使用，这样设计不好
                new ToolStripMenuItem(MainFormStrings.PlayMenu, null, playMenuItems) { Enabled = PreviewManager.IsSupported },
                new ToolStripMenuItem(MainFormStrings.HelpMenu, null, helpMenuItems)
            });
            return menu;
        }

        /// <summary>
        /// 勾选式设置菜单项：初始状态取自 <paramref name="get"/>，每次点击切换后把新值交给 <paramref name="set"/>。
        /// </summary>
        private static ToolStripMenuItem CreateSettingToggle(string text, Func<bool> get, Action<bool> set)
        {
            var item = new ToolStripMenuItem(text)
            {
                CheckOnClick = true,
                Checked = get()
            };
            item.CheckedChanged += (s, e) => set(item.Checked);
            return item;
        }
    }
}
