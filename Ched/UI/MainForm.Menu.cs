using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

using Ched.Core;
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
                    var args = new ScoreBookImportPluginArgs(stream);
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

            var allowOutOfBoundsItem = new ToolStripMenuItem(MainFormStrings.AllowOutOfBoundsSelection, null, (s, e) =>
            {
                var item = s as ToolStripMenuItem;
                item.Checked = !item.Checked;
                NoteView.AllowOutOfBoundsSelection = item.Checked;
                ApplicationSettings.Default.AllowOutOfBoundsSelection = item.Checked;
            })
            {
                Checked = ApplicationSettings.Default.AllowOutOfBoundsSelection
            };

            var handFilterItem = new ToolStripMenuItem(MainFormStrings.FilterOperationsByHand, null, (s, e) =>
            {
                var item = s as ToolStripMenuItem;
                item.Checked = !item.Checked;
                NoteView.FilterOperationsByHand = item.Checked;
                ApplicationSettings.Default.FilterOperationsByHand = item.Checked;
            })
            {
                Checked = ApplicationSettings.Default.FilterOperationsByHand,
                ToolTipText = "开启后，拖动/移动音符时只操作与手上种类一致的音符（物件或轨道）。\n剪切/粘贴/镜像始终按手上的种类执行（复制总是复制全部），不受此开关影响。"
            };

            ToolStripMenuItem buildScorePluginItem(IScorePlugin p) => new ToolStripMenuItem(p.DisplayName, null, (s, e) =>
            {
                CommitChanges();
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
                    p.Run(new ScorePluginArgs(() => ScoreBook.Score.Clone(), noteView.SelectedRange, noteView.CurrentTick, noteView.QuantizeTick, updateScore));
                }
                catch (Exception ex)
                {
                    Program.DumpExceptionTo(ex, "plugin_exception.json");
                    MessageBox.Show(this, ErrorStrings.PluginException, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            });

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

            var newChartImageModeItem = new ToolStripMenuItem("开启新版模式")
            {
                CheckOnClick = true,
                Checked = ApplicationSettings.Default.UseNewChartImageMode
            };
            newChartImageModeItem.CheckedChanged += (s, e) =>
                ApplicationSettings.Default.UseNewChartImageMode = newChartImageModeItem.Checked;
            var exportChartImageItem = shortcutItemBuilder.BuildItem(Commands.ExportChartImage, "纵条图导出(&I)");

            var widenLaneWidthMenuItem = shortcutItemBuilder.BuildItem(Commands.WidenLaneWidth, MainFormStrings.WidenLaneWidth);
            var narrowLaneWidthMenuItem = shortcutItemBuilder.BuildItem(Commands.NarrowLaneWidth, MainFormStrings.NarrowLaneWidth);

            NoteView.UnitLaneWidthChanged += (s, e) =>
            {
                widenLaneWidthMenuItem.Enabled = CanWidenLaneWidth;
                narrowLaneWidthMenuItem.Enabled = CanNarrowLaneWidth;
            };

            var hideJointsItem = new ToolStripMenuItem("不绘制中继点与DAMAGE")
            {
                CheckOnClick = true,
                Checked = noteView.HideSlideJointsAndDamages,
                ToolTipText = "开启后，Slide 的中继点（终点除外）与 DAMAGE 不再绘制，也不能用鼠标编辑。\nSlide 本体与 BULLET 照常绘制。"
            };
            hideJointsItem.CheckedChanged += (s, e) =>
                noteView.HideSlideJointsAndDamages = hideJointsItem.Checked;

            var viewMenuItems = new ToolStripItem[]
            {
                newChartImageModeItem,
                exportChartImageItem,
                new ToolStripSeparator(),
                widenLaneWidthMenuItem, narrowLaneWidthMenuItem,
                new ToolStripSeparator(),
                hideJointsItem
            };


            var insertBpmItem = shortcutItemBuilder.BuildItem(Commands.InsertBpmChange, "BPM");
            var insertHighSpeedItem = shortcutItemBuilder.BuildItem(Commands.InsertHighSpeedChange, MainFormStrings.HighSpeed);
            var insertTimeSignatureItem = shortcutItemBuilder.BuildItem(Commands.InsertTimeSignatureChange, MainFormStrings.TimeSignature);

            // 模板以选区创建，并在 CurrentTick 插入。
            var insertTemplateMenu = new ToolStripMenuItem("插入模板");
            insertTemplateMenu.DropDownOpening += (s, e) => RebuildSubtemplates(insertTemplateMenu);
            RebuildSubtemplates(insertTemplateMenu);

            var insertMenuItems = new ToolStripItem[]
            {
                insertBpmItem,
                insertHighSpeedItem,
                insertTimeSignatureItem,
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
                owner.DropDownItems.Add(new ToolStripMenuItem("新建模板…", null, (s, e) => AddTemplate(owner)));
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
                    MessageBox.Show(this, "模板插入失败：" + ex.Message, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            void AddTemplate(ToolStripMenuItem owner)
            {
                var selected = noteView.GetSelectedNotesForApi();
                if (!selected.GetShortNotes().Any() && selected.Holds.Count == 0
                    && selected.Slides.Count == 0 && selected.Slas.Count == 0
                    && selected.Crushes.Count == 0 && selected.Lines.Count == 0
                    && selected.LineChips.Count == 0 && selected.LineLongs.Count == 0
                    && selected.Bullets.Count == 0)
                {
                    MessageBox.Show(this, "选区内没有可保存的音符。", Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                try
                {
                    var json = SelectionApiSerializer.SerializeFragment(selected);
                    var existingNames = NoteTemplateStore.Load().Select(p => p.Name);
                    using (var form = new NoteTemplateNameForm(existingNames))
                    {
                        if (form.ShowDialog(this) != DialogResult.OK) return;
                        NoteTemplateStore.Add(new NoteTemplate(form.TemplateName, json));
                        RebuildSubtemplates(owner);
                        MessageBox.Show(this, "模板已保存：" + form.TemplateName, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "模板保存失败：" + ex.Message, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            var playItem = shortcutItemBuilder.BuildItem(Commands.PlayPreview, MainFormStrings.Play);

            var stopItem = new ToolStripMenuItem(MainFormStrings.Stop, null, (s, e) => StopPreview(true));

            var slowDownPreviewItem = new ToolStripMenuItem(MainFormStrings.SlowDownPreview, null, (s, e) =>
            {
                var item = s as ToolStripMenuItem;
                item.Checked = !item.Checked;
                ApplicationSettings.Default.IsSlowDownPreviewEnabled = item.Checked;
            })
            {
                Checked = ApplicationSettings.Default.IsSlowDownPreviewEnabled
            };

            var isAbortAtLastNoteItem = new ToolStripMenuItem(MainFormStrings.AbortAtLastNote, null, (s, e) =>
            {
                var item = s as ToolStripMenuItem;
                item.Checked = !item.Checked;
                PreviewManager.IsStopAtLastNote = item.Checked;
                ApplicationSettings.Default.IsPreviewAbortAtLastNote = item.Checked;
            })
            {
                Checked = ApplicationSettings.Default.IsPreviewAbortAtLastNote
            };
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
                new ToolStripMenuItem(MainFormStrings.VersionInfo, null, (s, e) => new VersionInfoForm().ShowDialog(this))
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
    }
}
