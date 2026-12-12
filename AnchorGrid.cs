// ============================================================================
//  LaserRD - Grille 3 x 3 "Origine pièce" (comme dans RDWorks)
//  Contrôle Windows Forms affiché dans le PropertyManager (WindowFromHandle).
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Drawing;
using System.Windows.Forms;

namespace LaserRD
{
    public class AnchorGrid : UserControl
    {
        private readonly RadioButton[] _rb = new RadioButton[9];
        private static readonly string[] Tips =
        {
            "Haut gauche", "Haut centre", "Haut droite",
            "Milieu gauche", "Centre", "Milieu droite",
            "Bas gauche", "Bas centre", "Bas droite"
        };

        /// <summary>Déclenché quand l'utilisateur choisit un autre point.</summary>
        public event EventHandler SelectionChanged;

        public AnchorGrid()
        {
            const int step = 22, margin = 8;
            Size = new Size(margin * 2 + step * 3, margin * 2 + step * 3 - 6);
            BackColor = SystemColors.Window;
            var tt = new ToolTip();
            for (int i = 0; i < 9; i++)
            {
                var r = new RadioButton
                {
                    AutoSize = false,
                    Size = new Size(16, 16),
                    Location = new Point(margin + (i % 3) * step, margin + (i / 3) * (step - 2)),
                    Tag = i,
                    TabStop = true
                };
                tt.SetToolTip(r, Tips[i] + " : position de la tête laser sur la pièce au démarrage");
                r.CheckedChanged += (s, e) =>
                {
                    var rb = (RadioButton)s;
                    if (rb.Checked) SelectionChanged?.Invoke(this, EventArgs.Empty);
                };
                _rb[i] = r;
                Controls.Add(r);
            }
            _rb[0].Checked = true;
        }

        /// <summary>Index du point choisi : 0 = haut gauche ... 8 = bas droite (ligne par ligne).</summary>
        public int Selected
        {
            get { for (int i = 0; i < 9; i++) if (_rb[i].Checked) return i; return 0; }
            set { _rb[Math.Max(0, Math.Min(8, value))].Checked = true; }
        }
    }
}
