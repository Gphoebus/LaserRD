// ============================================================================
//  LaserRD - Onglet « Laser RD » du volet de gauche de la pièce (avec son icône)
//  Interface Windows Forms : onglets Travail, Bibliothèque, Configuration.
//  Les entités sont prises dans la sélection SolidWorks au clic sur un bouton
//  (« Prendre la sélection ») et mémorisées par références persistantes.
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using LaserRD.Core;

namespace LaserRD
{
    [ComVisible(true)]
    [ProgId(LaserPane.ProgIdName)]
    [Guid("6d1c3a52-4f0b-4b8e-9a51-2c7e8f3b9d41")]
    public class LaserPane : UserControl
    {
        public const string ProgIdName = "LaserRD.LaserPane";

        private ISldWorks _app;
        private LaserConfig _cfg;
        private MaterialLibrary _lib;
        private JobState _st;
        private bool _loading;                 // vrai pendant le remplissage des champs par le programme
        private string _docKey = "";
        private readonly Timer _docTimer = new Timer { Interval = 400 };
        private readonly Timer _cfgTimer = new Timer { Interval = 800 };
        private readonly ToolTip _tt = new ToolTip { AutoPopDelay = 15000 };
        private readonly ImageList _colors = new ImageList { ImageSize = new Size(12, 12), ColorDepth = ColorDepth.Depth24Bit };
        private DateTime _confirmDelete = DateTime.MinValue, _confirmReset = DateTime.MinValue;
        private bool _libDirty;
        // Un onglet par pièce ouverte : la configuration et la bibliothèque enregistrées par l'un
        // sont relues par les autres quand leur pièce redevient active.
        private static int s_cfgGen, s_libGen;
        private int _cfgGen, _libGen;

        // ---- Onglet Travail ----
        private Label _lblDoc, _lblProj, _lblEnt, _lblStartHint, _lblCorner;
        private ListView _lv;
        private TextBox _txtName, _txtFolder, _txtFile, _txtResult;
        private RadioButton _rCut, _rEng;
        private ComboBox _cmbMat;
        private Panel _pCut, _pEng;
        private NumericUpDown _nSpeed, _nPower, _nMinPower, _nKerf, _nPasses, _nESpeed, _nEPower, _nEStep, _nEPasses;
        private ComboBox _cmbSide;
        private CheckBox _chkHoles, _chkOutline, _chkSvg;
        private Control _workBody;

        // ---- Onglet Bibliothèque ----
        private ListBox _lbMat;
        private TextBox _lName;
        private NumericUpDown _lThick, _lSpeed, _lPower, _lMinPower, _lKerf, _lPasses, _lESpeed, _lEPower, _lEStep, _lEPasses;
        private ComboBox _lSide;
        private Label _lblLib;

        // ---- Onglet Configuration ----
        private ComboBox _cmbCtl, _cmbOrient;
        private NumericUpDown _nBedW, _nBedH;
        private RadioButton _rStartCur, _rStartOrig, _rStartMach;
        private AnchorGrid _grid;
        private TextBox _txtCfgFolder, _txtCfgLib;
        private Label _lblFolderHint, _lblLibHint, _lblCfg;

        private static readonly string[] SideNames = { "out : pièce à la cote (conseillé)", "in : chute à la cote", "on : sur le trait" };

        public LaserPane()
        {
            Font = Ui.Normal;
            BackColor = SystemColors.Window;
            ForeColor = SystemColors.ControlText;   // jamais la couleur « ambiante » du conteneur SolidWorks
            for (int i = 0; i < LaserExport.Palette.Length; i++)
            {
                var bmp = new Bitmap(12, 12);
                int c = LaserExport.Palette[i];
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb((c >> 16) & 255, (c >> 8) & 255, c & 255));
                    g.DrawRectangle(Pens.Gray, 0, 0, 11, 11);
                }
                _colors.Images.Add(bmp);
            }
            _docTimer.Tick += (s, e) => { _docTimer.Stop(); Safe("Document", ReloadDoc); };
            _cfgTimer.Tick += (s, e) => { _cfgTimer.Stop(); Safe("Configuration", SaveConfig); };
        }

        /// <summary>
        /// SolidWorks, renseigné par le complément au démarrage. Un onglet créé par SolidWorks (contrôle ActiveX)
        /// peut n'être construit qu'au premier affichage : il s'initialise alors tout seul avec cette référence.
        /// </summary>
        public static ISldWorks App;
        private bool _inited;
        public bool IsInitialized => _inited;

        private bool _diagDone;

        /// <summary>Au premier affichage : mise en page + dessin forcés, et diagnostic dans log.txt.</summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                try
                {
                    PerformLayout();
                    Invalidate(true);
                    Update();
                    if (_diagDone) return;
                    _diagDone = true;
                    int all = 0, vis = 0;
                    CountChildren(this, ref all, ref vis);
                    var parent = PaneNative.GetParent(Handle);
                    Log.Write("Onglet Laser RD affiché : taille " + Width + " x " + Height + ", " + vis + "/" + all
                        + " contrôles visibles, DPI " + DeviceDpi + ", parent " + PaneNative.ClassOf(parent)
                        + ", fil " + PaneNative.GetWindowThreadProcessId(Handle, out _) + "/" + PaneNative.GetCurrentThreadId());
                }
                catch (Exception ex) { Log.Write("Onglet Laser RD : diagnostic : " + ex.Message); }
            }));
        }

        private static void CountChildren(Control c, ref int all, ref int vis)
        {
            foreach (Control k in c.Controls)
            {
                all++;
                if (k.Visible && k.Width > 0 && k.Height > 0) vis++;
                CountChildren(k, ref all, ref vis);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!_inited && App != null)
                BeginInvoke(new Action(() => { if (!_inited) Safe("Initialisation", () => Init(App)); }));
        }

        /// <summary>Appelé par le complément juste après la création du volet (sans effet la 2e fois).</summary>
        public void Init(ISldWorks app)
        {
            if (_inited) { DocChanged(); return; }
            _inited = true;
            _app = app;
            _cfg = LaserConfig.Load();
            if (LaserConfig.LoadError != null) Log.Write("Configuration illisible : " + LaserConfig.LoadError);
            try { _lib = MaterialLibrary.Load(_cfg.LibraryPathOrDefault); }
            catch (Exception ex) { Log.Write("Bibliothèque illisible : " + ex.Message); _lib = MaterialLibrary.CreateDefault(); }
            _cfgGen = s_cfgGen; _libGen = s_libGen;
            BuildUi();
            LoadConfigUi();
            RefreshMaterials(0);
            DocChanged();
            Log.Write("Onglet Laser RD : prêt (LaserRD " + AppInfo.VersionText + ")");
        }

        /// <summary>Document actif changé : relecture un instant plus tard (jamais pendant l'évènement SolidWorks).</summary>
        public void DocChanged()
        {
            _docTimer.Stop();
            _docTimer.Start();
        }

        private void Safe(string what, Action a)
        {
            try { a(); }
            catch (Exception ex)
            {
                Log.Write("Volet " + what + " : " + ex);
                if (_txtResult != null) _txtResult.Text = "Erreur (" + what + ") : " + ex.Message;
            }
        }

        // =====================================================================
        //  Construction de l'interface
        // =====================================================================
        private void BuildUi()
        {
            SuspendLayout();
            var tabs = new TabControl { Dock = DockStyle.Fill };
            var tWork = new TabPage("Travail");
            var tLib = new TabPage("Bibliothèque");
            var tCfg = new TabPage("Configuration");
            tabs.TabPages.AddRange(new[] { tWork, tLib, tCfg });
            Controls.Add(tabs);
            BuildWork(Page(tWork));
            BuildLibrary(Page(tLib));
            BuildConfig(Page(tCfg));
            ResumeLayout(true);
        }

        /// <summary>Colonne défilante d'un onglet : les groupes prennent toute la largeur.</summary>
        private FlowLayoutPanel Page(TabPage tp)
        {
            tp.BackColor = SystemColors.Window;
            var f = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoScroll = true, Padding = new Padding(2)
            };
            f.Resize += (s, e) => FitWidth(f);
            f.ControlAdded += (s, e) => FitWidth(f);
            tp.Controls.Add(f);
            return f;
        }

        private static void FitWidth(FlowLayoutPanel f)
        {
            int w = Math.Max(180, f.ClientSize.Width - f.Padding.Horizontal - 8);
            foreach (Control c in f.Controls)
            {
                c.MinimumSize = new Size(w, 0);
                c.MaximumSize = new Size(w, 0);
                c.Width = w;
            }
        }

        private TableLayoutPanel Group(Control parent, string title)
        {
            var g = new GroupBox { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 4, 6, 6), Font = Ui.Bold };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Font = Ui.Normal };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(t);
            parent.Controls.Add(g);
            return t;
        }

        private T Row<T>(TableLayoutPanel t, string label, T c, string tip = null) where T : Control
        {
            var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 4, 0) };
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            t.Controls.Add(l);
            t.Controls.Add(c);
            if (tip != null) { _tt.SetToolTip(l, tip); _tt.SetToolTip(c, tip); }
            return c;
        }

        private T Full<T>(TableLayoutPanel t, T c, string tip = null) where T : Control
        {
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            t.Controls.Add(c);
            t.SetColumnSpan(c, 2);
            if (tip != null) _tt.SetToolTip(c, tip);
            return c;
        }

        private Label Note(TableLayoutPanel t, string text, bool bold = false)
        {
            var l = new Label { Text = text, AutoSize = true, ForeColor = bold ? SystemColors.ControlText : SystemColors.GrayText, Margin = new Padding(0, 3, 0, 3) };
            if (bold) l.Font = Ui.Bold;
            t.Controls.Add(l);
            t.SetColumnSpan(l, 2);
            t.Resize += (s, e) => l.MaximumSize = new Size(Math.Max(100, t.ClientSize.Width - 4), 0);
            return l;
        }

        /// <summary>Boutons côte à côte, de même largeur, sur toute la largeur.</summary>
        private void Buttons(TableLayoutPanel t, params (string text, string tip, Action click, bool primary)[] bs)
        {
            var row = new TableLayoutPanel { ColumnCount = bs.Length, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
            foreach (var b in bs)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / bs.Length));
                var bt = new Button { Text = b.text, Dock = DockStyle.Fill, Height = Ui.ButtonHeight + 2, AutoEllipsis = true, Font = b.primary ? Ui.Bold : Ui.Normal, Margin = new Padding(1) };
                if (b.tip != null) _tt.SetToolTip(bt, b.tip);
                var act = b.click;
                bt.Click += (s, e) => Safe(b.text, act);
                row.Controls.Add(bt);
            }
            Full(t, row);
        }

        private static NumericUpDown Num(double min, double max, int decimals, double inc) => new NumericUpDown
        {
            Minimum = (decimal)min, Maximum = (decimal)max, DecimalPlaces = decimals, Increment = (decimal)inc,
            Width = 90, ThousandsSeparator = false
        };

        private static void SetNum(NumericUpDown n, double v)
        {
            decimal d = (decimal)Math.Round(v, n.DecimalPlaces);
            n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, d));
        }

        // ---------------------------------------------------------------- Travail
        private void BuildWork(FlowLayoutPanel p)
        {
            var head = Group(p, "LaserRD");
            _lblDoc = Note(head, "Ouvrez une pièce (.sldprt).", true);

            var body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new Padding(0) };
            p.Controls.Add(body);
            p.Resize += (s, e) => FitWidth(body, p);
            body.ControlAdded += (s, e) => FitWidth(body, p);
            _workBody = body;

            var g1 = Group(body, "1. Plaque : face ou plan de projection");
            _lblProj = Note(g1, "Non définie.");
            Note(g1, "Sélectionnez dans SolidWorks la face du dessus de la plaque (ou le Plan de dessus), puis :");
            Buttons(g1,
                ("Prendre la sélection", "Mémorise la face plane ou le plan sélectionné comme plan de projection", TakeProjection, true),
                ("Montrer", "Sélectionne dans SolidWorks la face ou le plan mémorisé", () => ShowRefs(_st?.ProjRef == null ? null : new List<object> { _st.ProjRef }), false));

            var g2 = Group(body, "2. Tracés (calques du programme)");
            _lv = new ListView
            {
                View = System.Windows.Forms.View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false,
                SmallImageList = _colors, Height = 120, HeaderStyle = ColumnHeaderStyle.Nonclickable, ShowItemToolTips = true
            };
            _lv.Columns.Add("Tracé", 110);
            _lv.Columns.Add("Travail", 60);
            _lv.Columns.Add("Réglages", 90);
            _lv.Columns.Add("Entités", 50);
            _lv.SelectedIndexChanged += (s, e) => { if (!_loading && _lv.SelectedIndices.Count == 1) Safe("Tracé", () => SelectTrace(_lv.SelectedIndices[0])); };
            Full(g2, _lv, "Un tracé = un calque du .rd (couleur du calque à gauche). Les gravures sont faites avant les découpes.");
            Buttons(g2,
                ("Ajouter", "Nouveau tracé avec les réglages du tracé choisi", AddTrace, false),
                ("Supprimer", "Supprime le tracé choisi (le modèle n'est pas modifié)", DeleteTrace, false),
                ("▲", "Monte le tracé dans la liste", () => MoveTrace(-1), false),
                ("▼", "Descend le tracé dans la liste", () => MoveTrace(1), false));
            _txtName = Row(g2, "Nom :", new TextBox(), "Nom du tracé (ex. Logo, Contour, Trous)");
            _txtName.TextChanged += (s, e) => { if (!_loading && _st != null) { _st.CurTrace.Name = _txtName.Text.Trim().Length > 0 ? _txtName.Text.Trim() : "Tracé"; RefreshTraceRow(_st.Cur); } };
            var types = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            _rCut = new RadioButton { Text = "Découpe", AutoSize = true, Checked = true };
            _rEng = new RadioButton { Text = "Gravure", AutoSize = true };
            types.Controls.Add(_rCut); types.Controls.Add(_rEng);
            Row(g2, "Type :", types, "Découpe : le laser traverse la plaque (avec kerf). Gravure : surfaces remplies de lignes, traits marqués.");
            _rCut.CheckedChanged += (s, e) => { if (!_loading && _st != null && _rCut.Checked) { _st.CurTrace.Engrave = false; ShowTraceParams(); RefreshTraceRow(_st.Cur); } };
            _rEng.CheckedChanged += (s, e) => { if (!_loading && _st != null && _rEng.Checked) { _st.CurTrace.Engrave = true; ShowTraceParams(); RefreshTraceRow(_st.Cur); } };
            _lblEnt = Note(g2, "Entités : aucune.");
            Note(g2, "Sélectionnez dans SolidWorks les faces, arêtes ou esquisses du tracé, puis :");
            Buttons(g2,
                ("Prendre la sélection", "Remplace les entités du tracé par la sélection actuelle de SolidWorks", () => TakeEntities(false), true),
                ("Ajouter", "Ajoute la sélection actuelle aux entités du tracé", () => TakeEntities(true), false));
            Buttons(g2,
                ("Montrer", "Sélectionne dans SolidWorks les entités du tracé", () => ShowRefs(_st?.CurTrace.Refs), false),
                ("Vider", "Retire toutes les entités du tracé", ClearEntities, false));

            var g3 = Group(body, "3. Réglages du tracé");
            _cmbMat = Row(g3, "Matériau :", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, "Remplit les réglages ci-dessous ; ils restent modifiables pour ce tracé");
            _cmbMat.SelectedIndexChanged += (s, e) => { if (!_loading && _st != null && _cmbMat.SelectedIndex >= 0) Safe("Matériau", () => ApplyMaterial(_cmbMat.SelectedIndex)); };

            _pCut = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
            var tc = SubTable(_pCut, "Découpe");
            _nSpeed = Row(tc, "Vitesse (mm/s) :", Num(0.1, 1000, 1, 1), "Vitesse de découpe");
            _nPower = Row(tc, "Puissance max (%) :", Num(0, 100, 1, 1));
            _nMinPower = Row(tc, "Puissance angles (%) :", Num(0, 100, 1, 1), "Puissance mini dans les angles (0 = égale à la max)");
            _nKerf = Row(tc, "Kerf (mm) :", Num(0, 2, 3, 0.005), "Largeur du trait mesurée ; le trajet est décalé de la moitié");
            _cmbSide = Row(tc, "Côté du kerf :", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
            _cmbSide.Items.AddRange(SideNames);
            _chkHoles = Full(tc, new CheckBox { Text = "Trous à la cote aussi", AutoSize = true, Checked = true }, "Le trajet passe dans le trou, qui garde son diamètre");
            _nPasses = Row(tc, "Passes :", Num(1, 20, 0, 1), "Nombre de passages sur chaque contour");
            Full(g3, _pCut);

            _pEng = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0), Visible = false };
            var te = SubTable(_pEng, "Gravure");
            _nESpeed = Row(te, "Vitesse (mm/s) :", Num(0.1, 1000, 1, 5));
            _nEPower = Row(te, "Puissance (%) :", Num(0, 100, 1, 1));
            _nEStep = Row(te, "Pas des lignes (mm) :", Num(0.02, 5, 2, 0.01), "Écart entre deux lignes de remplissage (0,1 mm = gravure dense)");
            _nEPasses = Row(te, "Passes :", Num(1, 20, 0, 1));
            _chkOutline = Full(te, new CheckBox { Text = "Graver aussi le contour des surfaces", AutoSize = true, Checked = true });
            Full(g3, _pEng);
            foreach (var n in new[] { _nSpeed, _nPower, _nMinPower, _nKerf, _nPasses, _nESpeed, _nEPower, _nEStep, _nEPasses })
                n.ValueChanged += (s, e) => KeepParams();
            _cmbSide.SelectedIndexChanged += (s, e) => KeepParams();
            _chkHoles.CheckedChanged += (s, e) => KeepParams();
            _chkOutline.CheckedChanged += (s, e) => KeepParams();

            var g4 = Group(body, "4. Programme .rd");
            var fRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0) };
            fRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _txtFolder = new TextBox { Dock = DockStyle.Fill };
            var bBrowse = new Button { Text = "…", Width = 28, Height = 22 };
            bBrowse.Click += (s, e) => Safe("Dossier", () => BrowseFolder(_txtFolder));
            fRow.Controls.Add(_txtFolder); fRow.Controls.Add(bBrowse);
            Row(g4, "Dossier :", fRow, "Dossier où le .rd est écrit (par défaut celui de l'onglet Configuration)");
            _txtFile = Row(g4, "Nom :", new TextBox(), "Vide = nom automatique : pièce_travail_matériau_épaisseur.rd");
            _chkSvg = Full(g4, new CheckBox { Text = "Aperçu .svg en plus", AutoSize = true }, "Écrit un .svg à côté du .rd pour vérifier la géométrie dans un navigateur");
            _lblCorner = Note(g4, "");
            Buttons(g4, ("Enregistrer le programme .rd", "Calcule les trajets et écrit le fichier", Export, true));
            Buttons(g4, ("Ouvrir le dossier", "Ouvre le dossier d'enregistrement dans l'Explorateur", OpenFolder, false));
            _txtResult = Full(g4, new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 130, BackColor = SystemColors.Window },
                "Compte rendu du dernier enregistrement");
        }

        private static void FitWidth(Control body, FlowLayoutPanel p)
        {
            int w = Math.Max(180, p.ClientSize.Width - p.Padding.Horizontal - 8);
            body.MinimumSize = new Size(w, 0); body.MaximumSize = new Size(w, 0); body.Width = w;
            foreach (Control c in body.Controls) { c.MinimumSize = new Size(w, 0); c.MaximumSize = new Size(w, 0); c.Width = w; }
        }

        private TableLayoutPanel SubTable(Panel host, string title)
        {
            var t = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Fill };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var l = new Label { Text = title, Font = Ui.Bold, AutoSize = true, Margin = new Padding(0, 6, 0, 2) };
            t.Controls.Add(l); t.SetColumnSpan(l, 2);
            host.Controls.Add(t);
            return t;
        }

        // ---------------------------------------------------------------- Bibliothèque
        private void BuildLibrary(FlowLayoutPanel p)
        {
            var g1 = Group(p, "1. Choisir un matériau");
            _lbMat = Full(g1, new ListBox { Height = 110, IntegralHeight = false });
            _lbMat.SelectedIndexChanged += (s, e) => { if (!_loading && _lbMat.SelectedIndex >= 0) Safe("Matériau", () => { bool lost = _libDirty; LoadEditor(_lbMat.SelectedIndex); if (lost) LibInfo("Modifications précédentes non enregistrées : abandonnées."); }); };
            Buttons(g1,
                ("Nouveau", "Valeurs de départ dans l'éditeur", NewMaterial, false),
                ("Dupliquer", "Copie le matériau affiché sous un nouveau nom", DuplicateMaterial, false),
                ("Supprimer", "Supprime le matériau (cliquer deux fois pour confirmer)", DeleteMaterial, false));

            var g2 = Group(p, "2. Caractéristiques");
            _lName = Row(g2, "Nom :", new TextBox(), "Ex. PMMA, Medium, Contreplaqué peuplier");
            _lThick = Row(g2, "Épaisseur (mm) :", Num(0.1, 50, 1, 0.5));
            Note(g2, "Découpe", true);
            _lSpeed = Row(g2, "Vitesse (mm/s) :", Num(0.1, 1000, 1, 1));
            _lPower = Row(g2, "Puissance max (%) :", Num(0, 100, 1, 1));
            _lMinPower = Row(g2, "Puissance angles (%) :", Num(0, 100, 1, 1));
            _lKerf = Row(g2, "Kerf (mm) :", Num(0, 2, 3, 0.005));
            _lSide = Row(g2, "Côté du kerf :", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
            _lSide.Items.AddRange(SideNames);
            _lPasses = Row(g2, "Passes :", Num(1, 20, 0, 1));
            Note(g2, "Gravure", true);
            _lESpeed = Row(g2, "Vitesse (mm/s) :", Num(0.1, 1000, 1, 5));
            _lEPower = Row(g2, "Puissance (%) :", Num(0, 100, 1, 1));
            _lEStep = Row(g2, "Pas des lignes (mm) :", Num(0.02, 5, 2, 0.01));
            _lEPasses = Row(g2, "Passes :", Num(1, 20, 0, 1));
            foreach (var n in new[] { _lThick, _lSpeed, _lPower, _lMinPower, _lKerf, _lPasses, _lESpeed, _lEPower, _lEStep, _lEPasses })
                n.ValueChanged += (s, e) => { if (!_loading) SetDirty(true); };
            _lName.TextChanged += (s, e) => { if (!_loading) SetDirty(true); };
            _lSide.SelectedIndexChanged += (s, e) => { if (!_loading) SetDirty(true); };

            var g3 = Group(p, "3. Enregistrer");
            Buttons(g3, ("Enregistrer le matériau", "Ajoute le matériau, ou le remplace (même nom + même épaisseur)", SaveMaterial, true));
            Buttons(g3,
                ("Copier le tracé choisi", "Recopie ici les réglages du tracé choisi dans l'onglet Travail", CopyFromWork, false),
                ("Fichier JSON", "Ouvre le fichier bibliothèque dans le Bloc-notes", OpenLibraryFile, false));
            _lblLib = Note(g3, "Aucune modification.");
        }

        // ---------------------------------------------------------------- Configuration
        private void BuildConfig(FlowLayoutPanel p)
        {
            var g1 = Group(p, "Machine");
            _cmbCtl = Row(g1, "Contrôleur :", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, "Carte Ruida de la machine (codage du .rd)");
            _cmbCtl.Items.AddRange(Controllers.Names);
            _cmbOrient = Row(g1, "Orientation :", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, "Standard = comme RDWorks (recommandé)");
            _cmbOrient.Items.AddRange(LaserConfig.OrientationNames);
            _nBedW = Row(g1, "Zone X (mm) :", Num(0, 3000, 0, 10), "Course utile en X. 0 = pas de contrôle de dépassement");
            _nBedH = Row(g1, "Zone Y (mm) :", Num(0, 3000, 0, 10), "Course utile en Y. 0 = pas de contrôle de dépassement");

            var g2 = Group(p, "Démarrage du cycle");
            _rStartCur = Full(g2, new RadioButton { Text = "la position actuelle de la tête", AutoSize = true });
            _rStartOrig = Full(g2, new RadioButton { Text = "l'origine définie (touche Origin)", AutoSize = true });
            _rStartMach = Full(g2, new RadioButton { Text = "le zéro machine (coordonnées absolues)", AutoSize = true });
            Note(g2, "Point de la pièce placé sous la tête :");
            _grid = Full(g2, new AnchorGrid());
            _grid.Anchor = AnchorStyles.Left;
            _lblStartHint = Note(g2, "");

            var g3 = Group(p, "Dossier des programmes .rd");
            _txtCfgFolder = Full(g3, new TextBox(), "Vide = dossier de la pièce");
            Buttons(g3, ("Parcourir…", "Choisir le dossier (ex. la clé USB)", () => { BrowseFolder(_txtCfgFolder); }, false));
            _lblFolderHint = Note(g3, "");

            var g4 = Group(p, "Fichier bibliothèque de matériaux");
            _txtCfgLib = Full(g4, new TextBox(), "Vide = " + MaterialLibrary.DefaultPath + ". Un dossier réseau partage la bibliothèque entre les postes.");
            Buttons(g4, ("Choisir…", "Choisir un fichier .json existant ou nouveau", BrowseLibrary, false));
            _lblLibHint = Note(g4, "");

            var g5 = Group(p, "Réglages et aide");
            _lblCfg = Note(g5, "Enregistrement automatique à chaque modification.");
            Buttons(g5,
                ("Ouvrir le dossier", "Ouvre " + Path.GetDirectoryName(LaserConfig.ConfigPath), () => Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(LaserConfig.ConfigPath) + "\""), false),
                ("Valeurs d'usine", "Remet les réglages par défaut (cliquer deux fois pour confirmer)", ResetConfig, false));
            Buttons(g5, ("Aide : mode d'emploi de LaserRD", "Ouvre l'aide dans le navigateur", OpenHelp, true));
            Note(g5, "LaserRD version " + AppInfo.VersionText + " · Phoebus du F.L.A.L.");

            _cmbCtl.SelectedIndexChanged += (s, e) => CfgChanged();
            _cmbOrient.SelectedIndexChanged += (s, e) => CfgChanged();
            _nBedW.ValueChanged += (s, e) => CfgChanged();
            _nBedH.ValueChanged += (s, e) => CfgChanged();
            foreach (var r in new[] { _rStartCur, _rStartOrig, _rStartMach }) r.CheckedChanged += (s, e) => { if (((RadioButton)s).Checked) CfgChanged(); };
            _grid.SelectionChanged += (s, e) => CfgChanged();
            _txtCfgFolder.TextChanged += (s, e) => { UpdatePathHints(); CfgChanged(); };
            _txtCfgLib.TextChanged += (s, e) => { UpdatePathHints(); CfgChanged(); };
        }

        // =====================================================================
        //  Document actif et tracés
        // =====================================================================
        private void ReloadDoc()
        {
            if (_app == null) return;
            SyncShared();
            var doc = _app.ActiveDoc as IModelDoc2;
            bool part = false;
            try { part = doc != null && doc.GetType() == (int)swDocumentTypes_e.swDocPART; } catch { }
            if (!part)
            {
                _st = null; _docKey = "";
                _lblDoc.Text = "Ouvrez une pièce (.sldprt) : LaserRD travaille sur les pièces.";
                _workBody.Enabled = false;
                return;
            }
            string key = JobState.DocKey(doc);
            _workBody.Enabled = true;
            string title = "";
            try { title = doc.GetTitle(); } catch { }
            _lblDoc.Text = "Pièce : " + title;
            if (key == _docKey && _st != null) return;
            _docKey = key;
            _st = JobState.For(key, DefaultMaterial());
            Log.Write("Volet : document " + title);
            _txtFolder.Text = LaserExport.DefaultFolder(_cfg, doc.GetPathName() ?? "");
            _txtFile.Text = "";
            RefreshProjection();
            RefreshTraceList();
            ShowTrace();
        }

        /// <summary>Relit la configuration / la bibliothèque si un autre onglet Laser RD les a enregistrées.</summary>
        private void SyncShared()
        {
            if (_cfgGen != s_cfgGen && !_cfgTimer.Enabled)
            {
                _cfg = LaserConfig.Load();
                LoadConfigUi();
                _cfgGen = s_cfgGen;
            }
            if (_libGen != s_libGen && !_libDirty)
            {
                try { _lib = MaterialLibrary.Load(_cfg.LibraryPathOrDefault); } catch (Exception ex) { Log.Write("Bibliothèque illisible : " + ex.Message); }
                RefreshMaterials(Math.Max(0, _cmbMat.SelectedIndex));
                _libGen = s_libGen;
            }
        }

        private Material DefaultMaterial()
        {
            int i = _cmbMat.SelectedIndex;
            if (i >= 0 && i < _lib.Materials.Count) return _lib.Materials[i];
            return _lib.Materials.Count > 0 ? _lib.Materials[0] : new Material();
        }

        private void RefreshProjection()
        {
            _lblProj.Text = _st?.ProjRef == null ? "Non définie : le .rd ne peut pas être calculé."
                : "✓ " + (_st.ProjName.Length > 0 ? _st.ProjName : "définie");
        }

        private static string TraceSettings(JobTrace t)
        {
            var m = t.Params;
            return t.Engrave ? string.Format("{0:0.#} mm/s {1:0.#} %", m.EngraveSpeedOrDefault, m.EngravePowerOrDefault)
                             : string.Format("{0:0.#} mm/s {1:0.#} %", m.Speed, m.Power);
        }

        private ListViewItem TraceItem(JobTrace t, int i)
        {
            var it = new ListViewItem((i + 1) + ". " + t.Name, i % _colors.Images.Count);
            it.SubItems.Add(t.Engrave ? "gravure" : "découpe");
            it.SubItems.Add(TraceSettings(t));
            it.SubItems.Add(t.Refs.Count.ToString());
            it.ToolTipText = "Calque " + LaserExport.PaletteNames[i % LaserExport.PaletteNames.Length];
            return it;
        }

        private void RefreshTraceList()
        {
            if (_st == null) { _lv.Items.Clear(); return; }
            _loading = true;
            try
            {
                _lv.BeginUpdate();
                _lv.Items.Clear();
                for (int i = 0; i < _st.Traces.Count; i++) _lv.Items.Add(TraceItem(_st.Traces[i], i));
                if (_st.Cur >= 0 && _st.Cur < _lv.Items.Count) { _lv.Items[_st.Cur].Selected = true; _lv.Items[_st.Cur].Focused = true; }
                _lv.EndUpdate();
            }
            finally { _loading = false; }
        }

        private void RefreshTraceRow(int i)
        {
            if (_st == null || i < 0 || i >= _lv.Items.Count) return;
            var t = _st.Traces[i];
            var it = _lv.Items[i];
            it.Text = (i + 1) + ". " + t.Name;
            it.SubItems[1].Text = t.Engrave ? "gravure" : "découpe";
            it.SubItems[2].Text = TraceSettings(t);
            it.SubItems[3].Text = t.Refs.Count.ToString();
        }

        private void SelectTrace(int i)
        {
            if (_st == null || i < 0 || i >= _st.Traces.Count || i == _st.Cur) return;
            _st.Cur = i;
            ShowTrace();
        }

        /// <summary>Affiche le tracé choisi : nom, type, entités et réglages.</summary>
        private void ShowTrace()
        {
            if (_st == null) return;
            var t = _st.CurTrace;
            _loading = true;
            try
            {
                _txtName.Text = t.Name;
                _rCut.Checked = !t.Engrave;
                _rEng.Checked = t.Engrave;
                var m = t.Params;
                int mi = _lib.Materials.FindIndex(x => string.Equals(x.Name, m.Name, StringComparison.OrdinalIgnoreCase) && Math.Abs(x.Thickness - m.Thickness) < 1e-6);
                _cmbMat.SelectedIndex = mi;
                ShowParams(m, t);
            }
            finally { _loading = false; }
            ShowTraceParams();
            UpdateEntLabel();
        }

        private void UpdateEntLabel()
        {
            if (_st == null) return;
            int n = _st.CurTrace.Refs.Count;
            _lblEnt.Text = n == 0 ? "Entités : aucune (sans entité, le tracé est ignoré)." : "Entités : " + n + (n > 1 ? " mémorisées." : " mémorisée.");
        }

        private void ShowParams(Material m, JobTrace t)
        {
            SetNum(_nSpeed, m.Speed); SetNum(_nPower, m.Power); SetNum(_nMinPower, m.MinPower); SetNum(_nKerf, m.Kerf);
            _cmbSide.SelectedIndex = m.Side == KerfSide.Out ? 0 : m.Side == KerfSide.In ? 1 : 2;
            SetNum(_nPasses, m.CutPassesOrDefault);
            SetNum(_nESpeed, m.EngraveSpeedOrDefault); SetNum(_nEPower, m.EngravePowerOrDefault);
            SetNum(_nEStep, m.EngraveStepOrDefault); SetNum(_nEPasses, m.EngravePassesOrDefault);
            _chkHoles.Checked = t.InvertHoles;
            _chkOutline.Checked = t.Outline;
        }

        /// <summary>Seul le groupe utile (découpe ou gravure) est affiché.</summary>
        private void ShowTraceParams()
        {
            if (_st == null) return;
            bool eng = _st.CurTrace.Engrave;
            _pCut.Visible = !eng;
            _pEng.Visible = eng;
        }

        /// <summary>Les réglages affichés sont recopiés dans le tracé à chaque modification.</summary>
        private void KeepParams()
        {
            if (_loading || _st == null) return;
            var t = _st.CurTrace;
            var old = t.Params ?? new Material();
            t.Params = new Material
            {
                Name = old.Name, Thickness = old.Thickness,
                Speed = (double)_nSpeed.Value, Power = (double)_nPower.Value, MinPower = (double)_nMinPower.Value, Kerf = (double)_nKerf.Value,
                KerfSide = _cmbSide.SelectedIndex == 1 ? "in" : _cmbSide.SelectedIndex == 2 ? "on" : "out",
                CutPasses = (int)_nPasses.Value,
                EngraveSpeed = (double)_nESpeed.Value, EngravePower = (double)_nEPower.Value,
                EngraveStep = (double)_nEStep.Value, EngravePasses = (int)_nEPasses.Value
            };
            t.InvertHoles = _chkHoles.Checked;
            t.Outline = _chkOutline.Checked;
            RefreshTraceRow(_st.Cur);
        }

        private void ApplyMaterial(int i)
        {
            if (_st == null || i < 0 || i >= _lib.Materials.Count) return;
            var t = _st.CurTrace;
            t.Params = _lib.Materials[i].Clone();
            _loading = true;
            try { ShowParams(t.Params, t); } finally { _loading = false; }
            RefreshTraceRow(_st.Cur);
        }

        private void AddTrace()
        {
            if (_st == null) return;
            var c = _st.CurTrace;
            _st.Traces.Add(new JobTrace
            {
                Name = "Tracé " + (_st.Traces.Count + 1), Engrave = c.Engrave, Params = c.Params.Clone(),
                Outline = c.Outline, InvertHoles = c.InvertHoles
            });
            _st.Cur = _st.Traces.Count - 1;
            RefreshTraceList();
            ShowTrace();
            _txtName.Focus();
            _txtName.SelectAll();
        }

        private void DeleteTrace()
        {
            if (_st == null) return;
            if (_st.Traces.Count <= 1) { _lblEnt.Text = "Il faut garder au moins un tracé."; return; }
            _st.Traces.RemoveAt(_st.Cur);
            _st.Cur = Math.Max(0, Math.Min(_st.Cur, _st.Traces.Count - 1));
            RefreshTraceList();
            ShowTrace();
        }

        private void MoveTrace(int d)
        {
            if (_st == null) return;
            int i = _st.Cur, j = i + d;
            if (j < 0 || j >= _st.Traces.Count) return;
            var t = _st.Traces[i]; _st.Traces[i] = _st.Traces[j]; _st.Traces[j] = t;
            _st.Cur = j;
            RefreshTraceList();
        }

        // ---- Sélection SolidWorks (sur clic uniquement) ----
        private void TakeProjection()
        {
            if (_st == null) return;
            var doc = _app.ActiveDoc as IModelDoc2;
            var sel = doc?.SelectionManager as ISelectionMgr;
            if (sel == null) return;
            int n = sel.GetSelectedObjectCount2(-1);
            for (int i = 1; i <= n; i++)
            {
                object o = sel.GetSelectedObject6(i, -1);
                bool ok = false;
                if (o is IFace2 f) { try { ok = ((ISurface)f.GetSurface()).IsPlane(); } catch { } }
                else if (o is IFeature ft && ft.GetSpecificFeature2() is IRefPlane) ok = true;
                if (!ok) continue;
                _st.ProjRef = doc.Extension.GetPersistReference3(o);
                _st.ProjName = SwSelection.Kind(o);
                Log.Write("Volet : plan de projection = " + _st.ProjName);
                RefreshProjection();
                return;
            }
            _lblProj.Text = "⚠ Sélectionnez d'abord une face PLANE ou un plan (ex. Plan de dessus) dans SolidWorks.";
        }

        private void TakeEntities(bool append)
        {
            if (_st == null) return;
            int n; string kind;
            var refs = SwSelection.Take(_app, out n, out kind);
            if (n == 0) { _lblEnt.Text = "⚠ Rien n'est sélectionné dans SolidWorks."; return; }
            var t = _st.CurTrace;
            if (append) t.Refs.AddRange(refs); else t.Refs = refs;
            RefreshTraceRow(_st.Cur);
            UpdateEntLabel();
            _lblEnt.Text += " (dernière prise : " + n + " objet(s), dont " + kind + ")";
        }

        private void ClearEntities()
        {
            if (_st == null) return;
            _st.CurTrace.Refs.Clear();
            RefreshTraceRow(_st.Cur);
            UpdateEntLabel();
        }

        private void ShowRefs(List<object> refs)
        {
            if (refs == null || refs.Count == 0) return;
            int n = SwSelection.Show(_app, refs);
            Log.Write("Volet : " + n + " entité(s) montrée(s)");
        }

        // ---- Export ----
        private StartMode Start => (StartMode)Math.Max(0, Math.Min(2, _cfg.StartMode));
        private Anchor AnchorPoint => (Anchor)Math.Max(0, Math.Min(8, _cfg.DefaultAnchor));

        private void Export()
        {
            if (_st == null) { _txtResult.Text = "Ouvrez une pièce."; return; }
            Cursor = Cursors.WaitCursor;
            try
            {
                var r = LaserExport.Run(_app, _cfg, _st, Start, AnchorPoint, _txtFolder.Text, _txtFile.Text, _chkSvg.Checked);
                _txtResult.Text = r.Message;
                _txtResult.BackColor = r.Ok ? Color.FromArgb(235, 250, 235) : Color.FromArgb(255, 243, 224);
                RefreshTraceList();
            }
            finally { Cursor = Cursors.Default; }
        }

        private void OpenFolder()
        {
            string f = _txtFolder.Text.Trim().Trim('"');
            if (f.Length > 0 && Directory.Exists(f)) Process.Start("explorer.exe", "\"" + f + "\"");
            else _txtResult.Text = "Dossier introuvable : " + f;
        }

        private static void BrowseFolder(TextBox box)
        {
            using (var d = new FolderBrowserDialog { Description = "Dossier des programmes .rd", SelectedPath = box.Text.Trim().Trim('"') })
                if (d.ShowDialog() == DialogResult.OK) box.Text = d.SelectedPath;
        }

        // =====================================================================
        //  Bibliothèque
        // =====================================================================
        private void RefreshMaterials(int select)
        {
            _loading = true;
            try
            {
                var names = _lib.Materials.Select(m => m.DisplayName).ToArray();
                _cmbMat.Items.Clear(); _cmbMat.Items.AddRange(names);
                _lbMat.Items.Clear(); _lbMat.Items.AddRange(names);
                select = Math.Max(0, Math.Min(select, names.Length - 1));
                if (names.Length > 0) { _lbMat.SelectedIndex = select; }
            }
            finally { _loading = false; }
            if (_lib.Materials.Count > 0) LoadEditor(select);
            if (_st != null) ShowTrace();
        }

        private void LoadEditor(int i)
        {
            if (i < 0 || i >= _lib.Materials.Count) return;
            FillEditor(_lib.Materials[i]);
            SetDirty(false);
        }

        private void FillEditor(Material m)
        {
            _loading = true;
            try
            {
                _lName.Text = m.Name; SetNum(_lThick, m.Thickness);
                SetNum(_lSpeed, m.Speed); SetNum(_lPower, m.Power); SetNum(_lMinPower, m.MinPower); SetNum(_lKerf, m.Kerf);
                _lSide.SelectedIndex = m.Side == KerfSide.Out ? 0 : m.Side == KerfSide.In ? 1 : 2;
                SetNum(_lPasses, m.CutPassesOrDefault);
                SetNum(_lESpeed, m.EngraveSpeedOrDefault); SetNum(_lEPower, m.EngravePowerOrDefault);
                SetNum(_lEStep, m.EngraveStepOrDefault); SetNum(_lEPasses, m.EngravePassesOrDefault);
            }
            finally { _loading = false; }
        }

        private Material EditorMaterial() => new Material
        {
            Name = string.IsNullOrWhiteSpace(_lName.Text) ? "Sans nom" : _lName.Text.Trim(),
            Thickness = (double)_lThick.Value, Speed = (double)_lSpeed.Value, Power = (double)_lPower.Value,
            MinPower = (double)_lMinPower.Value, Kerf = (double)_lKerf.Value,
            KerfSide = _lSide.SelectedIndex == 1 ? "in" : _lSide.SelectedIndex == 2 ? "on" : "out",
            CutPasses = (int)_lPasses.Value, EngraveSpeed = (double)_lESpeed.Value, EngravePower = (double)_lEPower.Value,
            EngraveStep = (double)_lEStep.Value, EngravePasses = (int)_lEPasses.Value
        };

        private void SetDirty(bool d)
        {
            _libDirty = d;
            LibInfo(d ? "● Modifications non enregistrées." : "✓ Aucune modification en attente.");
        }

        private void LibInfo(string s) { if (_lblLib != null) _lblLib.Text = s; }

        private void NewMaterial()
        {
            FillEditor(new Material { Name = "Nouveau matériau" });
            SetDirty(true);
            _lName.Focus(); _lName.SelectAll();
        }

        private void DuplicateMaterial()
        {
            var m = EditorMaterial();
            m.Name += " (copie)";
            FillEditor(m);
            SetDirty(true);
        }

        private void DeleteMaterial()
        {
            int i = _lbMat.SelectedIndex;
            if (i < 0 || i >= _lib.Materials.Count) return;
            if ((DateTime.Now - _confirmDelete).TotalSeconds > 5)
            {
                _confirmDelete = DateTime.Now;
                LibInfo("Cliquez encore sur « Supprimer » dans les 5 s pour supprimer « " + _lib.Materials[i].Name + " ».");
                return;
            }
            _confirmDelete = DateTime.MinValue;
            string n = _lib.Materials[i].Name;
            _lib.Materials.RemoveAt(i);
            if (!SaveLibrary()) return;
            RefreshMaterials(i);
            LibInfo("Matériau supprimé : " + n);
        }

        private void SaveMaterial()
        {
            var m = EditorMaterial();
            _lib.Upsert(m);
            if (!SaveLibrary()) return;
            int i = _lib.Materials.FindIndex(x => string.Equals(x.Name, m.Name, StringComparison.OrdinalIgnoreCase) && Math.Abs(x.Thickness - m.Thickness) < 1e-6);
            RefreshMaterials(i);
            LibInfo("✓ Matériau enregistré : " + m.Name + " " + m.Thickness + " mm.");
        }

        private void CopyFromWork()
        {
            if (_st == null) return;
            var m = _st.CurTrace.Params.Clone();
            if (string.IsNullOrWhiteSpace(m.Name)) m.Name = _lName.Text;
            FillEditor(m);
            SetDirty(true);
        }

        private void OpenLibraryFile()
        {
            string p = _cfg.LibraryPathOrDefault;
            if (!File.Exists(p)) _lib.Save(p);
            Process.Start("notepad.exe", "\"" + p + "\"");
        }

        private bool SaveLibrary()
        {
            try { _lib.Save(_cfg.LibraryPathOrDefault); _libGen = ++s_libGen; return true; }
            catch (Exception ex) { LibInfo("Erreur d'écriture de la bibliothèque : " + ex.Message); return false; }
        }

        // =====================================================================
        //  Configuration
        // =====================================================================
        private void LoadConfigUi()
        {
            _loading = true;
            try
            {
                _cmbCtl.SelectedIndex = Math.Max(0, Array.IndexOf(Controllers.Names, _cfg.Controller));
                _cmbOrient.SelectedIndex = Math.Max(0, Math.Min(3, _cfg.Orientation));
                SetNum(_nBedW, _cfg.BedWidth); SetNum(_nBedH, _cfg.BedHeight);
                (_cfg.StartMode == 0 ? _rStartCur : _cfg.StartMode == 1 ? _rStartOrig : _rStartMach).Checked = true;
                _grid.Selected = _cfg.DefaultAnchor;
                _txtCfgFolder.Text = _cfg.SaveFolder ?? "";
                _txtCfgLib.Text = _cfg.LibraryPath ?? "";
            }
            finally { _loading = false; }
            UpdatePathHints();
            UpdateStartHint();
        }

        private void CfgChanged()
        {
            if (_loading) return;
            UpdateStartHint();
            _lblCfg.Text = "Modification en cours...";
            _cfgTimer.Stop();
            _cfgTimer.Start();
        }

        private static bool LibPathValid(string p) =>
            p.Length == 0 || (p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                              && Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(p)) ?? ""));

        private void SaveConfig()
        {
            string oldLib = Path.GetFullPath(_cfg.LibraryPathOrDefault);
            int c = _cmbCtl.SelectedIndex;
            _cfg.Controller = c >= 0 && c < Controllers.Names.Length ? Controllers.Names[c] : "RDC6442G";
            _cfg.Orientation = Math.Max(0, _cmbOrient.SelectedIndex);
            _cfg.BedWidth = (double)_nBedW.Value;
            _cfg.BedHeight = (double)_nBedH.Value;
            _cfg.StartMode = _rStartCur.Checked ? 0 : _rStartOrig.Checked ? 1 : 2;
            _cfg.DefaultAnchor = _grid.Selected;
            _cfg.SaveFolder = _txtCfgFolder.Text.Trim().Trim('"');
            string lib = _txtCfgLib.Text.Trim().Trim('"');
            bool ok = false;
            try { ok = LibPathValid(lib); } catch { }
            if (ok) _cfg.LibraryPath = lib;
            _cfg.Save();
            _cfgGen = ++s_cfgGen;
            string msg = "✓ Réglages enregistrés à " + DateTime.Now.ToString("HH:mm:ss") + ".";
            string newLib = Path.GetFullPath(_cfg.LibraryPathOrDefault);
            if (!string.Equals(oldLib, newLib, StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(newLib)) { _lib = MaterialLibrary.Load(newLib); msg += " Bibliothèque chargée."; }
                else { _lib.Save(newLib); msg += " Bibliothèque copiée dans le nouveau fichier."; }
                _libGen = ++s_libGen;
                RefreshMaterials(0);
            }
            if (_cfg.SaveFolder.Length > 0 && _st != null) _txtFolder.Text = _cfg.SaveFolder;
            _lblCfg.Text = msg;
            UpdateStartHint();
            Log.Write(msg + " " + LaserConfig.ConfigPath);
        }

        private void UpdateStartHint()
        {
            bool abs = _rStartMach.Checked;
            _grid.Enabled = !abs;
            _lblStartHint.Text = abs ? "Zéro machine : la grille ne sert pas (coordonnées absolues)." : "Pensez au Cadre (Frame) avant de lancer.";
            string start = _rStartCur.Checked ? "position de la tête" : _rStartOrig.Checked ? "origine définie" : "zéro machine";
            int ctl = _cmbCtl.SelectedIndex;
            if (_lblCorner != null)
                _lblCorner.Text = "Départ : " + start + (abs ? "" : ", " + ((Anchor)_grid.Selected)) + " · "
                                  + (ctl >= 0 ? Controllers.Names[ctl] : _cfg.Controller) + " (modifiable dans Configuration)";
        }

        private void UpdatePathHints()
        {
            string f = _txtCfgFolder.Text.Trim().Trim('"');
            _lblFolderHint.Text = f.Length == 0 ? "Vide : dossier de la pièce." : Directory.Exists(f) ? "✓ Dossier valide." : "⚠ Dossier introuvable (créé au 1er enregistrement).";
            string l = _txtCfgLib.Text.Trim().Trim('"');
            bool ok = false;
            try { ok = LibPathValid(l); } catch { }
            _lblLibHint.Text = l.Length == 0 ? "Vide : bibliothèque personnelle (AppData)."
                : !ok ? "⚠ Chemin non retenu : choisir un fichier .json dans un dossier existant."
                : File.Exists(l) ? "✓ Fichier utilisé." : "✓ Nouveau fichier : la bibliothèque actuelle y sera copiée.";
        }

        private void BrowseLibrary()
        {
            using (var d = new SaveFileDialog
            {
                Title = "Fichier bibliothèque de matériaux", Filter = "Bibliothèque LaserRD (*.json)|*.json",
                OverwritePrompt = false, CheckFileExists = false, FileName = "materials.json"
            })
            {
                string cur = _txtCfgLib.Text.Trim().Trim('"');
                if (cur.Length > 0) { try { d.InitialDirectory = Path.GetDirectoryName(Path.GetFullPath(cur)); d.FileName = Path.GetFileName(cur); } catch { } }
                if (d.ShowDialog() == DialogResult.OK) _txtCfgLib.Text = d.FileName;
            }
        }

        private void ResetConfig()
        {
            if ((DateTime.Now - _confirmReset).TotalSeconds > 5)
            {
                _confirmReset = DateTime.Now;
                _lblCfg.Text = "Cliquez encore sur « Valeurs d'usine » dans les 5 s pour confirmer.";
                return;
            }
            _confirmReset = DateTime.MinValue;
            _cfg = new LaserConfig();
            LoadConfigUi();
            SaveConfig();
            _lblCfg.Text = "✓ Valeurs d'usine rétablies.";
        }

        private void OpenHelp()
        {
            string p = AppInfo.HelpPath;
            if (!File.Exists(p)) { _lblCfg.Text = "⚠ Aide introuvable : " + p; return; }
            Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _docTimer.Dispose(); _cfgTimer.Dispose(); _tt.Dispose(); _colors.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>Fonctions Windows utilisées par l'onglet (diagnostic, clavier).</summary>
    internal static class PaneNative
    {
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        public static string ClassOf(IntPtr h)
        {
            if (h == IntPtr.Zero) return "(aucun)";
            var sb = new System.Text.StringBuilder(256);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }
    }

    /// <summary>
    /// Clavier de l'onglet quand il est affiché par son handle (fenêtre Windows Forms placée dans le volet) :
    /// sans cela, SolidWorks traite d'abord les touches comme ses raccourcis (Suppr supprimerait la fonction
    /// sélectionnée, S ouvrirait la barre de raccourcis...). Un crochet WH_GETMESSAGE sur le fil de SolidWorks
    /// remet les messages clavier destinés à l'onglet directement à Windows Forms, puis les neutralise (WM_NULL)
    /// pour que SolidWorks ne les voie pas.
    /// </summary>
    internal static class PaneKeyboard
    {
        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)]
        private struct MSG { public IntPtr hwnd; public int message; public IntPtr wParam; public IntPtr lParam; public int time; public int x, y; }
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG m);

        private const int WH_GETMESSAGE = 3, PM_REMOVE = 1;
        private const int WM_KEYFIRST = 0x0100, WM_KEYLAST = 0x0109;
        private static HookProc _proc;      // gardé en champ : le ramasse-miettes ne doit pas le libérer
        private static IntPtr _hook = IntPtr.Zero;

        public static void Install()
        {
            if (_hook != IntPtr.Zero) return;
            _proc = Proc;
            _hook = SetWindowsHookEx(WH_GETMESSAGE, _proc, IntPtr.Zero, PaneNative.GetCurrentThreadId());
            Log.Write("Clavier de l'onglet : " + (_hook == IntPtr.Zero ? "crochet NON installé" : "crochet installé"));
        }

        public static void Uninstall()
        {
            if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        private static IntPtr Proc(int code, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (code >= 0 && wParam.ToInt64() == PM_REMOVE)
                {
                    var m = (MSG)Marshal.PtrToStructure(lParam, typeof(MSG));
                    if (m.message >= WM_KEYFIRST && m.message <= WM_KEYLAST && m.hwnd != IntPtr.Zero)
                    {
                        var c = Control.FromChildHandle(m.hwnd);
                        var top = c;
                        while (top != null && !(top is LaserPane)) top = top.Parent;
                        if (top != null)
                        {
                            var wm = Message.Create(m.hwnd, m.message, m.wParam, m.lParam);
                            if (!c.PreProcessMessage(ref wm))
                            {
                                TranslateMessage(ref m);
                                DispatchMessage(ref m);
                            }
                            m.message = 0;          // WM_NULL : SolidWorks ne traite pas cette touche
                            Marshal.StructureToPtr(m, lParam, false);
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Clavier de l'onglet : " + ex.Message); }
            return CallNextHookEx(_hook, code, wParam, lParam);
        }
    }
}
