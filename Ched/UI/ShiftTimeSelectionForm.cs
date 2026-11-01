using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

using Ched.Localization;
using Ched.Plugins;

namespace Ched.UI
{
    public partial class ShiftTimeSelectionForm : Form
    {
        private static readonly IReadOnlyList<(ShiftEvent.DurationType Type, string Text)> DurationTypes = new List<(ShiftEvent.DurationType, string)>()
        {
            (ShiftEvent.DurationType.Bar, PluginStrings.Bar),
            (ShiftEvent.DurationType.Beat, PluginStrings.Beat)
        };

        public int CountValue => (int)countBox.Value;

        public ShiftEvent.DurationType DurationType => DurationTypes[durationTypeBox.SelectedIndex].Type;

        public ShiftTimeSelectionForm()
        {
            InitializeComponent();
            EditorDialogUi.ConfigureAcceptCancel(this, buttonOK, buttonCancel);
            Text = PluginStrings.ShiftTimeTitle;
            label1.Text = PluginStrings.ShiftTimeAmount;
            buttonCancel.Text = MainFormStrings.Cancel;

            countBox.Minimum = -10000;
            countBox.Maximum = 10000;
            countBox.Value = 1;
            durationTypeBox.DropDownStyle = ComboBoxStyle.DropDownList;
            durationTypeBox.Items.AddRange(DurationTypes.Select(p => p.Text).ToArray());
            durationTypeBox.SelectedIndex = 0;
        }
    }
}
