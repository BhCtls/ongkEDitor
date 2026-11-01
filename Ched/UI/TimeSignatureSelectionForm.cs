using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

using Ched.Plugins;

namespace Ched.UI
{
    public partial class TimeSignatureSelectionForm : Form
    {
        public int Numerator
        {
            get { return numeratorBox.SelectedIndex + 1; }
            set { numeratorBox.SelectedIndex = Math.Min(Math.Max(value, 1), numeratorBox.Items.Count) - 1; }
        }

        public int DenominatorExponent
        {
            get { return denominatorBox.SelectedIndex + 1; }
            set { denominatorBox.SelectedIndex = Math.Min(Math.Max(value, 1), denominatorBox.Items.Count) - 1; }
        }

        public TimeSignatureSelectionForm()
        {
            InitializeComponent();
            EditorDialogUi.ConfigureAcceptCancel(this, buttonOK, buttonCancel);

            numeratorBox.DropDownStyle = ComboBoxStyle.DropDownList;
            denominatorBox.DropDownStyle = ComboBoxStyle.DropDownList;
            numeratorBox.Items.AddRange(Enumerable.Range(1, 32).Select(p => p.ToString()).ToArray());
            denominatorBox.Items.AddRange(Enumerable.Range(1, 6).Select(p => Math.Pow(2, p).ToString()).ToArray());
            Numerator = 4;
            DenominatorExponent = 2;
        }
    }
}
