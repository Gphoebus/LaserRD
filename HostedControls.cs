// ============================================================================
//  LaserRD - Petits contrôles Windows Forms affichés dans le PropertyManager
//  (WindowFromHandle, comme la grille "Origine pièce").
//   - ButtonBar  : boutons compacts côte à côte (les boutons natifs du
//                  PropertyManager sont étroits et coupent le texte) ;
//   - FolderTree : explorateur de dossiers intégré au panneau. Il remplace la
//                  boîte "Parcourir" de Windows : une fenêtre modale ouverte
//                  pendant que le panneau est affiché faisait planter SolidWorks.
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LaserRD
{
    internal static class Ui
    {
        public static readonly Font Normal = new Font("Segoe UI", 8.25f);
        public static readonly Font Bold = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        public const int ButtonHeight = 24, Gap = 4;
    }

    /// <summary>Description d'un bouton de ButtonBar.</summary>
    public class BarButton
    {
        public string Text, Tip;
        public Action Click;
        public bool Primary;
        public BarButton(string text, string tip, Action click, bool primary = false)
        { Text = text; Tip = tip; Click = click; Primary = primary; }
    }

    /// <summary>
    /// Rangées de boutons qui se partagent la largeur du panneau.
    /// Chaque tableau passé au constructeur est une rangée.
    /// </summary>
    public class ButtonBar : UserControl
    {
        private readonly List<Button[]> _rows = new List<Button[]>();
        private readonly ToolTip _tt = new ToolTip();
        /// <summary>Appelée autour de chaque clic (pour journaliser les erreurs sans faire planter SolidWorks).</summary>
        public static Action<Exception> OnError;

        public ButtonBar(params BarButton[][] rows)
        {
            BackColor = SystemColors.Window;
            Font = Ui.Normal;
            foreach (var row in rows)
            {
                var btns = row.Select(b =>
                {
                    var bt = new Button
                    {
                        Text = b.Text,
                        Font = b.Primary ? Ui.Bold : Ui.Normal,
                        FlatStyle = FlatStyle.System,
                        Height = Ui.ButtonHeight,
                        UseVisualStyleBackColor = true
                    };
                    if (!string.IsNullOrEmpty(b.Tip)) _tt.SetToolTip(bt, b.Tip);
                    var act = b.Click;
                    bt.Click += (s, e) =>
                    {
                        try { act?.Invoke(); }
                        catch (Exception ex) { OnError?.Invoke(ex); }
                    };
                    Controls.Add(bt);
                    return bt;
                }).ToArray();
                _rows.Add(btns);
            }
            Size = new Size(220, _rows.Count * (Ui.ButtonHeight + Ui.Gap) + Ui.Gap);
            Resize += (s, e) => LayoutButtons();
            LayoutButtons();
        }

        public Button this[int row, int col] => _rows[row][col];

        private void LayoutButtons()
        {
            int w = Math.Max(60, ClientSize.Width - 2);
            int y = Ui.Gap / 2;
            foreach (var row in _rows)
            {
                int n = row.Length;
                int bw = (w - (n - 1) * Ui.Gap) / n;
                for (int i = 0; i < n; i++)
                    row[i].SetBounds(1 + i * (bw + Ui.Gap), y, i == n - 1 ? w - i * (bw + Ui.Gap) : bw, Ui.ButtonHeight);
                y += Ui.ButtonHeight + Ui.Gap;
            }
        }
    }

    /// <summary>
    /// Explorateur de dossiers (et éventuellement de fichiers) intégré au panneau.
    /// Les sous-dossiers ne sont lus qu'à l'ouverture d'un nœud.
    /// </summary>
    public class FolderTree : UserControl
    {
        private readonly TreeView _tree;
        private readonly string _filePattern;   // null = dossiers seulement
        private const string Dummy = "\u0001";

        /// <summary>Déclenché quand l'utilisateur clique un dossier ou un fichier : chemin complet.</summary>
        public event Action<string> PathChosen;

        public FolderTree(string filePattern, int height)
        {
            _filePattern = filePattern;
            BackColor = SystemColors.Window;
            Size = new Size(220, height);
            _tree = new TreeView
            {
                Dock = DockStyle.Fill,
                Font = Ui.Normal,
                HideSelection = false,
                ShowLines = true,
                FullRowSelect = false,
                BorderStyle = BorderStyle.FixedSingle
            };
            Controls.Add(_tree);
            _tree.BeforeExpand += (s, e) => Fill(e.Node);
            _tree.AfterSelect += (s, e) =>
            {
                if (e.Action == TreeViewAction.Unknown) return;   // sélection faite par le programme
                if (e.Node?.Tag is string p) PathChosen?.Invoke(p);
            };
            LoadRoots();
        }

        private void LoadRoots()
        {
            _tree.BeginUpdate();
            try
            {
                _tree.Nodes.Clear();
                AddRoot("Documents", System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments));
                AddRoot("Bureau", System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory));
                foreach (var d in DriveInfo.GetDrives())
                {
                    string label = d.Name.TrimEnd('\\');
                    try
                    {
                        if (d.DriveType == DriveType.Removable) label += " (clé USB)";
                        else if (d.DriveType == DriveType.Network) label += " (réseau)";
                        else if (d.DriveType == DriveType.CDRom) continue;
                        if (d.DriveType != DriveType.Network && d.IsReady && !string.IsNullOrEmpty(d.VolumeLabel)) label += " " + d.VolumeLabel;
                    }
                    catch { }
                    AddRoot(label, d.Name);
                }
            }
            finally { _tree.EndUpdate(); }
        }

        private void AddRoot(string text, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            var n = new TreeNode(text) { Tag = path };
            n.Nodes.Add(Dummy);
            _tree.Nodes.Add(n);
        }

        /// <summary>Lit le contenu d'un dossier au moment où on l'ouvre.</summary>
        private void Fill(TreeNode node)
        {
            if (node.Nodes.Count != 1 || node.Nodes[0].Text != Dummy) return;
            node.Nodes.Clear();
            string path = node.Tag as string;
            if (path == null) return;
            Cursor = Cursors.WaitCursor;
            _tree.BeginUpdate();
            try
            {
                var di = new DirectoryInfo(path);
                foreach (var sub in di.GetDirectories().Where(Visible).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    var n = new TreeNode(sub.Name) { Tag = sub.FullName };
                    n.Nodes.Add(Dummy);   // le contenu sera lu à l'ouverture
                    node.Nodes.Add(n);
                }
                if (_filePattern != null)
                    foreach (var f in di.GetFiles(_filePattern).Where(Visible).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
                        node.Nodes.Add(new TreeNode(f.Name) { Tag = f.FullName, ForeColor = Color.DarkBlue });
            }
            catch (Exception ex)
            {
                node.Nodes.Add(new TreeNode("(accès impossible : " + ex.Message + ")") { ForeColor = Color.Gray });
            }
            finally
            {
                _tree.EndUpdate();
                Cursor = Cursors.Default;
            }
        }

        private static bool Visible(FileSystemInfo f)
        {
            try { return (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0; }
            catch { return false; }
        }

        /// <summary>Ouvre l'arborescence jusqu'au chemin donné (s'il existe) et le sélectionne.</summary>
        public void ShowPath(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return;
                path = Path.GetFullPath(path.Trim().Trim('"'));
                if (!Directory.Exists(path) && !File.Exists(path)) path = Path.GetDirectoryName(path);
                if (path == null || !Directory.Exists(path) && !File.Exists(path)) return;
                // racine : le lecteur
                string root = Path.GetPathRoot(path);
                TreeNode cur = _tree.Nodes.Cast<TreeNode>()
                    .FirstOrDefault(n => string.Equals((n.Tag as string)?.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
                if (cur == null) return;
                string acc = root;
                foreach (var part in path.Substring(root.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    Fill(cur);
                    cur.Expand();
                    acc = Path.Combine(acc, part);
                    var next = cur.Nodes.Cast<TreeNode>()
                        .FirstOrDefault(n => string.Equals(n.Tag as string, acc, StringComparison.OrdinalIgnoreCase));
                    if (next == null) break;
                    cur = next;
                }
                _tree.SelectedNode = cur;
                cur.EnsureVisible();
            }
            catch { }
        }
    }
}
