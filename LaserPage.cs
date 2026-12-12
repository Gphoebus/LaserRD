// ============================================================================
//  LaserRD - Panneau PropertyManager (à gauche, à la place du FeatureManager)
//  Onglet "Travail"      : projection, tracés (calques) avec type de travail, matériau, conditions,
//                          origine du cycle, enregistrement du .rd
//  Onglet "Bibliothèque" : édition complète des matériaux
//  Onglet "Configuration": contrôleur (RDC6442G), chemins, coin du zéro machine
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SolidWorks.Interop.swpublished;
using LaserRD.Core;

namespace LaserRD
{
    // Visible en COM : SolidWorks appelle ce gestionnaire d'événements à travers COM
    [System.Runtime.InteropServices.ComVisible(true)]
    public class LaserPage : IPropertyManagerPage2Handler9
    {
        // Identifiants des onglets, groupes et contrôles
        private const int TabWork = 1, TabLib = 2, TabCfg = 3;
        private const int OptCut = 6, OptEngrave = 7;
        private const int GrpSel = 10, SelFace = 11, SelTrace = 12;
        private const int GrpTrace = 14, CmbTrace = 15, TxtTrace = 16, BtnTraceAdd = 17, BtnTraceRename = 18, BtnTraceDel = 19;
        private const int GrpMat = 20, CmbMat = 21;
        private const int GrpCut = 30, NumSpeed = 31, NumPower = 32, NumMinPower = 33, NumKerf = 34,
                          OptOut = 35, OptIn = 36, OptOn = 37, ChkHoles = 38, NumPasses = 39;
        private const int GrpEngrave = 40, NumEngSpeed = 41, NumEngPower = 42, NumEngStep = 43, NumEngPasses = 44, ChkEngOutline = 45;
        private const int GrpStart = 50, OptStartCurrent = 51, OptStartOrigin = 52, OptStartMachine = 53;
        private const int GrpAnchor = 60, GridAnchor = 61;
        private const int GrpOut = 70, ChkSvg = 73, BtnSave = 74, TxtFolder = 76, TxtFile = 77, BtnOpenFolder = 78;
        // Onglet Bibliothèque
        private const int GrpLib = 80, TxtName = 81, NumThick = 82, BtnLibSave = 83, BtnLibDel = 84, BtnLibOpen = 85,
                          CmbLib = 86, BtnLibNew = 87, BtnLibFromWork = 88;
        private const int GrpLibCut = 90, LNumSpeed = 91, LNumPower = 92, LNumMinPower = 93, LNumKerf = 94,
                          LOptOut = 95, LOptIn = 96, LOptOn = 97, LNumPasses = 98;
        private const int GrpLibEng = 100, LNumEngSpeed = 101, LNumEngPower = 102, LNumEngStep = 103, LNumEngPasses = 104;
        private const int GrpLibAct = 105, BtnLibDup = 106, HostLibBar = 140, HostLibSave = 141, HostLibTools = 142;
        // Onglet Configuration
        private const int GrpCfgCtl = 110, CmbCtl = 111;
        private const int GrpCfgPaths = 115, TxtCfgFolder = 116, TxtCfgLib = 117, GrpCfgLib = 118;
        private const int OptCorTL = 121, OptCorTR = 122, OptCorBL = 123, OptCorBR = 124;
        private const int GrpCfgAnchor = 125, CmbAnchor = 126;
        private const int NumBedW = 131, NumBedH = 132;
        private const int GrpCfgAct = 134, BtnCfgReset = 135, BtnCfgOpen = 136, BtnHelp = 137;
        private const int HostTreeFolder = 150, HostTreeLib = 151, HostCfgBar = 152, HostTraceBar = 160, HostSaveBar = 161;
        private int _labelId = 300;

        private static readonly string[] AnchorNames =
            { "Haut gauche", "Haut centre", "Haut droite", "Milieu gauche", "Centre", "Milieu droite", "Bas gauche", "Bas centre", "Bas droite" };

        private const int MarkFace = 1, MarkTrace = 2;

        private readonly ISldWorks _app;
        private IPropertyManagerPage2 _page;
        private IPropertyManagerPageSelectionbox _selFace, _selTrace;
        private IPropertyManagerPageCombobox _cmbTrace;
        private IPropertyManagerPageTextbox _txtTrace;
        private IPropertyManagerPageCombobox _cmbMat;
        private IPropertyManagerPageTextbox _txtName, _txtFolder, _txtFile;
        private IPropertyManagerPageNumberbox _numThick, _numSpeed, _numPower, _numMinPower, _numKerf, _numEngSpeed, _numEngPower, _numEngStep, _numPasses, _numEngPasses;
        private IPropertyManagerPageOption _optCut, _optEngrave, _optOut, _optIn, _optOn;
        private IPropertyManagerPageOption _optStartCurrent, _optStartOrigin, _optStartMachine;
        private AnchorGrid _anchorGrid;
        private IPropertyManagerPageCheckbox _chkEngOutline;
        private static bool _lastOutline = true;
        private IPropertyManagerPageCheckbox _chkHoles, _chkSvg;
        private IPropertyManagerPageLabel _lblInfo, _lblCorner, _lblStartHint;
        private IPropertyManagerPageGroup _gCut, _gEng;
        // Bibliothèque (éditeur)
        private IPropertyManagerPageCombobox _cmbLib;
        private IPropertyManagerPageNumberbox _lSpeed, _lPower, _lMinPower, _lKerf, _lPasses, _lEngSpeed, _lEngPower, _lEngStep, _lEngPasses;
        private IPropertyManagerPageOption _lOut, _lIn, _lOn;
        private IPropertyManagerPageLabel _lblLib;
        // Configuration
        private IPropertyManagerPageCombobox _cmbCtl;
        private IPropertyManagerPageTextbox _txtCfgFolder, _txtCfgLib;
        private IPropertyManagerPageOption _corTL, _corTR, _corBL, _corBR;
        private IPropertyManagerPageNumberbox _numBedW, _numBedH;
        private IPropertyManagerPageLabel _lblCfg, _lblFolderHint, _lblLibHint;
        private FolderTree _treeFolder, _treeLib;
        private readonly List<Control> _hosted = new List<Control>();
        /// <summary>Onglet de chaque contrôle Windows Forms hébergé (pour l'afficher / le masquer au changement d'onglet).</summary>
        private readonly Dictionary<Control, int> _hostTab = new Dictionary<Control, int>();
        private int _curTab = TabWork;
        private System.Windows.Forms.Timer _cfgTimer;          // enregistrement automatique différé de la configuration
        private bool _libDirty;                                // éditeur de matériau modifié et non enregistré
        private DateTime _confirmDelete = DateTime.MinValue, _confirmReset = DateTime.MinValue;

        // ---- Tracés (calques) : chaque tracé = ses entités + son type de travail + ses paramètres ----
        private class Trace
        {
            public string Name = "Tracé";
            public bool Engrave;
            public Material Params = new Material();
            public bool Outline = true, InvertHoles = true;
            /// <summary>Références persistantes SolidWorks des entités (survivent au changement de tracé).</summary>
            public List<object> Refs = new List<object>();
            public string Caption(int i) => (i + 1) + ". " + Name + " - " + (Engrave ? "gravure" : "découpe") + " (" + Refs.Count + " entité(s))";
        }
        private class DocState
        {
            public List<Trace> Traces = new List<Trace>();
            public int Cur;
            public object ProjRef;
        }
        /// <summary>Tracés mémorisés par document pendant la session SolidWorks.</summary>
        private static readonly Dictionary<string, DocState> _states = new Dictionary<string, DocState>(StringComparer.OrdinalIgnoreCase);
        private DocState _st;
        private bool _suppress;   // vrai pendant les changements faits par le programme
        private bool _ready;
        private bool _selDirty;   // sélection modifiée, pas encore mémorisée dans le tracé      // vrai une fois les sélections du tracé courant restaurées
        /// <summary>Couleurs des calques Ruida (0xBBGGRR), comme la palette de RDWorks.</summary>
        private static readonly int[] Palette = { 0xFF0000, 0x0000FF, 0x00A000, 0xFF00FF, 0xFFFF00, 0x00C0FF, 0x0080FF, 0x800080, 0x808080, 0x004080 };

        private LaserConfig _cfg;
        private MaterialLibrary _lib;
        private bool _active;   // vrai seulement entre l'affichage et la fermeture du panneau
        private static string _lastFolder;
        // Réglages mémorisés d'une ouverture du panneau à l'autre (pendant la session SolidWorks)
        private static bool _lastSvg = false;
        private static int _lastMaterial = 0;

        private readonly int _grpOpts = (int)(swAddGroupBoxOptions_e.swGroupBoxOptions_Visible | swAddGroupBoxOptions_e.swGroupBoxOptions_Expanded);
        private readonly int _ctlOpts = (int)(swAddControlOptions_e.swControlOptions_Visible | swAddControlOptions_e.swControlOptions_Enabled);
        private readonly short _left = (short)swPropertyManagerPageControlLeftAlign_e.swControlAlign_LeftEdge;
        private readonly short _indent = (short)swPropertyManagerPageControlLeftAlign_e.swControlAlign_Indent;

        public LaserPage(SwAddin addin)
        {
            _app = addin.SwApp;
            _cfg = LaserConfig.Load();
            if (LaserConfig.LoadError != null) Log.Write("Configuration illisible : " + LaserConfig.LoadError);
            try { _lib = MaterialLibrary.Load(_cfg.LibraryPathOrDefault); }
            catch (Exception ex)
            {
                _lib = MaterialLibrary.CreateDefault();
                _app.SendMsgToUser2("Bibliothèque illisible, valeurs par défaut utilisées :\n" + ex.Message,
                    (int)swMessageBoxIcon_e.swMbWarning, (int)swMessageBoxBtn_e.swMbOk);
            }
            Build();
        }

        public void Show() => _page.Show2(0);

        // --------------------------------------------------------------------
        //  Construction de l'interface
        // --------------------------------------------------------------------
        private void Build()
        {
            int err = 0;
            int opts = (int)(swPropertyManagerPageOptions_e.swPropertyManagerOptions_OkayButton |
                             swPropertyManagerPageOptions_e.swPropertyManagerOptions_CancelButton);
            _page = (IPropertyManagerPage2)_app.CreatePropertyManagerPage("Découpe laser (.rd)", opts, this, ref err);
            if (_page == null || err != (int)swPropertyManagerPageStatus_e.swPropertyManagerPage_Okay)
                throw new InvalidOperationException("Impossible de créer le panneau (code " + err + ").");
            _page.SetMessage3("1) Face ou plan de projection. 2) Pour chaque tracé (calque) : type de travail, paramètres, " +
                              "contours ou surfaces. Gravures puis découpes. Si aucun tracé n'a d'entité, le contour de la face est découpé.",
                (int)swPropertyManagerPageMessageVisibility.swImportantMessageBox,
                (int)swPropertyManagerPageMessageExpanded.swMessageBoxExpand, "LaserRD");

            Log.Write("Panneau : création des onglets");
            string icoDir = Path.Combine(Path.GetDirectoryName(typeof(LaserPage).Assembly.Location), "Icons");
            var tWork = (IPropertyManagerPageTab)_page.AddTab(TabWork, "Travail", Path.Combine(icoDir, "tab_travail.bmp"), 0);
            var tLib = (IPropertyManagerPageTab)_page.AddTab(TabLib, "Bibliothèque", Path.Combine(icoDir, "tab_biblio.bmp"), 0);
            var tCfg = (IPropertyManagerPageTab)_page.AddTab(TabCfg, "Configuration", Path.Combine(icoDir, "tab_config.bmp"), 0);
            Log.Write("Panneau : onglets créés");

            // ================= Onglet Travail =================
            // Parcours en 4 étapes numérotées, dans l'ordre des gestes : où ? quoi ? comment ? enregistrer.
            // ---- 1. Projection ----
            var gSel = Group(tWork, GrpSel, "1. Plaque (projection)");
            _selFace = SelBox(gSel, SelFace, "Face ou plan de projection",
                "Cliquez la face du dessus de la plaque, ou le Plan de dessus si cette face doit être gravée",
                MarkFace, 20, true, swUserPreferenceIntegerValue_e.swSystemColorsSelectedItem1, swSelectType_e.swSelFACES, swSelectType_e.swSelDATUMPLANES);

            // ---- 2. Tracés (calques) ----
            var gTr = Group(tWork, GrpTrace, "2. Tracés (calques)");
            _cmbTrace = (IPropertyManagerPageCombobox)gTr.AddControl2(CmbTrace,
                (short)swPropertyManagerPageControlType_e.swControlType_Combobox, "Tracé courant", _left, _ctlOpts,
                "Chaque tracé devient un calque du programme .rd, avec son type de travail et ses réglages");
            _cmbTrace.Style = (int)swPropMgrPageComboBoxStyle_e.swPropMgrPageComboBoxStyle_EditBoxReadOnly;
            Host(gTr, HostTraceBar, new ButtonBar(new[]
            {
                new BarButton("Ajouter", "Crée un nouveau tracé ; sélectionnez ensuite ses entités", () => Click(BtnTraceAdd)),
                new BarButton("Renommer", "Donne au tracé courant le nom saisi ci-dessous", () => Click(BtnTraceRename)),
                new BarButton("Supprimer", "Supprime le tracé courant (les entités du modèle ne sont pas touchées)", () => Click(BtnTraceDel))
            }), "Gestion des tracés", TabWork);
            Label(gTr, "Nom :");
            _txtTrace = (IPropertyManagerPageTextbox)gTr.AddControl2(TxtTrace,
                (short)swPropertyManagerPageControlType_e.swControlType_Textbox, "Nom du tracé", _indent, _ctlOpts, "Nom du tracé (ex. Logo, Contour, Trous)");
            Label(gTr, "Type de travail :");
            _optCut = Option(gTr, OptCut, "Découpe (traverse la plaque)", _indent);
            _optEngrave = Option(gTr, OptEngrave, "Gravure (surfaces remplies, traits marqués)", _indent);
            Label(gTr, "Contours / surfaces :");
            _selTrace = SelBox(gTr, SelTrace, "Entités du tracé",
                "Découpe : arêtes, segments, esquisses ou faces (contour). Gravure : faces (remplissage) ou traits (marquage)",
                MarkTrace, 80, false, swUserPreferenceIntegerValue_e.swSystemColorsSelectedItem2,
                swSelectType_e.swSelFACES, swSelectType_e.swSelEDGES, swSelectType_e.swSelSKETCHSEGS,
                swSelectType_e.swSelEXTSKETCHSEGS, swSelectType_e.swSelSKETCHES);

            // ---- 3. Réglages du tracé : matériau, puis SEUL le groupe utile (découpe OU gravure) est affiché ----
            var gMat = Group(tWork, GrpMat, "3. Réglages du tracé");
            Label(gMat, "Matériau :");
            _cmbMat = (IPropertyManagerPageCombobox)gMat.AddControl2(CmbMat,
                (short)swPropertyManagerPageControlType_e.swControlType_Combobox, "Matériau", _indent, _ctlOpts,
                "Remplit les réglages ci-dessous ; vous pouvez ensuite les ajuster pour ce travail");
            _cmbMat.Style = (int)swPropMgrPageComboBoxStyle_e.swPropMgrPageComboBoxStyle_EditBoxReadOnly;

            _gCut = Group(tWork, GrpCut, "Découpe");
            var gCut = _gCut;
            Label(gCut, "Vitesse (mm/s) :");
            _numSpeed = Number(gCut, NumSpeed, "Vitesse de découpe en mm/s (unité Ruida)", 0.1, 1000, 1);
            Label(gCut, "Puissance max / min dans les angles (%) :");
            _numPower = Number(gCut, NumPower, "Puissance maximale en %", 0, 100, 1);
            _numMinPower = Number(gCut, NumMinPower, "Puissance mini dans les angles en % (0 = égale à la max)", 0, 100, 1);
            Label(gCut, "Kerf, largeur du trait (mm) :");
            _numKerf = Number(gCut, NumKerf, "Largeur du trait laser mesurée ; le trajet est décalé de la moitié", 0, 2, 0.005);
            Label(gCut, "Côté du kerf :");
            _optOut = Option(gCut, OptOut, "out : pièce à la cote (conseillé)", _indent);
            _optIn = Option(gCut, OptIn, "in : chute à la cote", _indent);
            _optOn = Option(gCut, OptOn, "on : sur le trait", _indent);
            _chkHoles = Check(gCut, ChkHoles, "Trous à la cote aussi",
                "Coché (conseillé) : pour les trous, le trajet passe à l'intérieur du trou, qui garde ainsi son diamètre");
            _chkHoles.Checked = true;
            Label(gCut, "Nombre de passes :");
            _numPasses = Integer(gCut, NumPasses, "Nombre de passages du laser sur chaque contour (1 par défaut)", 1, 20);

            _gEng = Group(tWork, GrpEngrave, "Gravure");
            var gEng = _gEng;
            Label(gEng, "Vitesse (mm/s) :");
            _numEngSpeed = Number(gEng, NumEngSpeed, "Vitesse de gravure en mm/s", 0.1, 1000, 5);
            Label(gEng, "Puissance (%) :");
            _numEngPower = Number(gEng, NumEngPower, "Puissance de gravure en %", 0, 100, 1);
            Label(gEng, "Pas entre les lignes (mm) :");
            _numEngStep = Number(gEng, NumEngStep, "Écart entre deux lignes de remplissage (0,1 mm = gravure dense)", 0.02, 5, 0.01);
            Label(gEng, "Nombre de passes :");
            _numEngPasses = Integer(gEng, NumEngPasses, "Nombre de fois où la gravure est répétée (1 par défaut)", 1, 20);
            _chkEngOutline = Check(gEng, ChkEngOutline, "Graver aussi le contour",
                "Trace le bord de chaque surface gravée (et de ses trous) en plus du remplissage : bords plus nets");
            _chkEngOutline.Checked = _lastOutline;

            // ---- 4. Programme .rd ----
            var gOut = Group(tWork, GrpOut, "4. Programme .rd");
            Label(gOut, "Dossier :");
            _txtFolder = (IPropertyManagerPageTextbox)gOut.AddControl2(TxtFolder,
                (short)swPropertyManagerPageControlType_e.swControlType_Textbox, "Dossier", _indent, _ctlOpts,
                "Dossier où le .rd est écrit (par défaut celui de l'onglet Configuration)");
            Label(gOut, "Nom (vide = automatique) :");
            _txtFile = (IPropertyManagerPageTextbox)gOut.AddControl2(TxtFile,
                (short)swPropertyManagerPageControlType_e.swControlType_Textbox, "Nom", _indent, _ctlOpts,
                "Laisser vide pour un nom automatique : pièce_travail_matériau_épaisseur.rd");
            try
            {
                string dp = (_app.ActiveDoc as IModelDoc2)?.GetPathName() ?? "";
                _txtFolder.Text = DefaultFolder(dp);
            }
            catch { }
            _chkSvg = Check(gOut, ChkSvg, "Aperçu .svg en plus", "Écrit un fichier .svg à côté du .rd pour vérifier la géométrie dans un navigateur");
            _chkSvg.Checked = _lastSvg;
            _lblCorner = Label(gOut, CornerText());
            Host(gOut, HostSaveBar, new ButtonBar(new[]
            {
                new BarButton("Enregistrer le programme .rd", "Calcule les trajets et écrit le fichier ; un compte rendu s'affiche ensuite", () => Click(BtnSave), true)
            }, new[]
            {
                new BarButton("Ouvrir le dossier", "Ouvre le dossier d'enregistrement dans l'Explorateur", () => Click(BtnOpenFolder))
            }), "Enregistrement", TabWork);
            _lblInfo = Label(gOut, "");

            // ================= Onglet Bibliothèque : éditeur complet =================
            // Principe : 1) choisir   2) modifier   3) enregistrer (bouton principal en bas, état affiché)
            var gLib = Group(tLib, GrpLib, "1. Choisir un matériau");
            _cmbLib = (IPropertyManagerPageCombobox)gLib.AddControl2(CmbLib,
                (short)swPropertyManagerPageControlType_e.swControlType_Combobox, "Matériau à modifier", _left, _ctlOpts,
                "Matériau affiché et modifié dans cet onglet");
            _cmbLib.Style = (int)swPropMgrPageComboBoxStyle_e.swPropMgrPageComboBoxStyle_EditBoxReadOnly;
            Host(gLib, HostLibBar, new ButtonBar(new[]
            {
                new BarButton("Nouveau", "Vide les champs avec des valeurs de départ", () => Click(BtnLibNew)),
                new BarButton("Dupliquer", "Copie le matériau affiché sous un nouveau nom (à enregistrer)", () => Click(BtnLibDup)),
                new BarButton("Supprimer", "Supprime le matériau affiché (cliquer deux fois pour confirmer)", () => Click(BtnLibDel))
            }), "Actions sur la liste des matériaux", TabLib);

            var gId = Group(tLib, GrpLibAct, "2. Caractéristiques");
            Label(gId, "Nom :");
            _txtName = (IPropertyManagerPageTextbox)gId.AddControl2(TxtName,
                (short)swPropertyManagerPageControlType_e.swControlType_Textbox, "Nom", _indent, _ctlOpts, "Nom du matériau (ex. PMMA, Medium, Contreplaqué peuplier)");
            Label(gId, "Épaisseur (mm) :");
            _numThick = Number(gId, NumThick, "Épaisseur de la plaque en mm (nom + épaisseur identifient le matériau)", 0.1, 50, 0.5);

            var gLibCut = Group(tLib, GrpLibCut, "Découpe");
            Label(gLibCut, "Vitesse (mm/s) :");
            _lSpeed = Number(gLibCut, LNumSpeed, "Vitesse de découpe en mm/s", 0.1, 1000, 1);
            Label(gLibCut, "Puissance max / min dans les angles (%) :");
            _lPower = Number(gLibCut, LNumPower, "Puissance maximale en %", 0, 100, 1);
            _lMinPower = Number(gLibCut, LNumMinPower, "Puissance mini dans les angles en % (0 = égale à la max)", 0, 100, 1);
            Label(gLibCut, "Kerf, largeur du trait (mm) :");
            _lKerf = Number(gLibCut, LNumKerf, "Largeur du trait laser mesurée en mm ; le contour est décalé de la moitié", 0, 2, 0.005);
            Label(gLibCut, "Côté du kerf :");
            _lOut = Option(gLibCut, LOptOut, "out : pièce à la cote (conseillé)", _indent);
            _lIn = Option(gLibCut, LOptIn, "in : chute à la cote", _indent);
            _lOn = Option(gLibCut, LOptOn, "on : sur le trait", _indent);
            Label(gLibCut, "Nombre de passes :");
            _lPasses = Integer(gLibCut, LNumPasses, "Nombre de passes de découpe", 1, 20);

            var gLibEng = Group(tLib, GrpLibEng, "Gravure");
            Label(gLibEng, "Vitesse (mm/s) :");
            _lEngSpeed = Number(gLibEng, LNumEngSpeed, "Vitesse de gravure en mm/s", 0.1, 1000, 5);
            Label(gLibEng, "Puissance (%) :");
            _lEngPower = Number(gLibEng, LNumEngPower, "Puissance de gravure en %", 0, 100, 1);
            Label(gLibEng, "Pas entre les lignes (mm) :");
            _lEngStep = Number(gLibEng, LNumEngStep, "Écart entre deux lignes de remplissage (0,1 mm = gravure dense)", 0.02, 5, 0.01);
            Label(gLibEng, "Nombre de passes :");
            _lEngPasses = Integer(gLibEng, LNumEngPasses, "Nombre de passes de gravure", 1, 20);

            var gLibSave = Group(tLib, GrpLibAct + 2, "3. Enregistrer");
            Host(gLibSave, HostLibSave, new ButtonBar(new[]
            {
                new BarButton("Enregistrer le matériau", "Ajoute le matériau, ou le remplace s'il existe (même nom + même épaisseur)", () => Click(BtnLibSave), true)
            }), "Enregistre le matériau dans la bibliothèque", TabLib);
            _lblLib = Label(gLibSave, "Aucune modification.");
            Host(gLibSave, HostLibTools, new ButtonBar(new[]
            {
                new BarButton("Copier l'onglet Travail", "Recopie ici les réglages ajustés dans l'onglet Travail (après un essai réussi)", () => Click(BtnLibFromWork)),
                new BarButton("Fichier JSON", "Ouvre le fichier bibliothèque dans le Bloc-notes", () => Click(BtnLibOpen))
            }), "Outils", TabLib);

            // ================= Onglet Configuration =================
            // Enregistrement AUTOMATIQUE à chaque modification : pas de bouton à ne pas oublier
            var gCtl = Group(tCfg, GrpCfgCtl, "Machine");
            Label(gCtl, "Contrôleur :");
            _cmbCtl = (IPropertyManagerPageCombobox)gCtl.AddControl2(CmbCtl,
                (short)swPropertyManagerPageControlType_e.swControlType_Combobox, "Contrôleur", _indent, _ctlOpts,
                "Carte de commande Ruida de la machine (codage du fichier .rd)");
            _cmbCtl.Style = (int)swPropMgrPageComboBoxStyle_e.swPropMgrPageComboBoxStyle_EditBoxReadOnly;
            _cmbCtl.AddItems(Controllers.Names);
            _cmbCtl.CurrentSelection = (short)Math.Max(0, Array.IndexOf(Controllers.Names, _cfg.Controller));
            // Le coin du zéro machine est géré par le contrôleur (réglage constructeur) : le fichier est toujours
            // écrit comme RDWorks. Ce réglage ne sert qu'à corriger une machine qui découperait à l'envers.
            Label(gCtl, "Orientation du tracé :");
            _corTL = Option(gCtl, OptCorTL, LaserConfig.OrientationNames[0] + " - recommandé", _indent);
            _corTR = Option(gCtl, OptCorTR, LaserConfig.OrientationNames[1], _indent);
            _corBL = Option(gCtl, OptCorBL, LaserConfig.OrientationNames[2], _indent);
            _corBR = Option(gCtl, OptCorBR, LaserConfig.OrientationNames[3], _indent);
            (_cfg.Orientation == 1 ? _corTR : _cfg.Orientation == 2 ? _corBL : _cfg.Orientation == 3 ? _corBR : _corTL).Checked = true;
            Label(gCtl, "Zone de travail X / Y (mm, 0 = sans contrôle) :");
            _numBedW = Number(gCtl, NumBedW, "Course utile en X (mm). 0 = pas de contrôle de dépassement", 0, 3000, 10);
            _numBedW.Value = _cfg.BedWidth;
            _numBedH = Number(gCtl, NumBedH, "Course utile en Y (mm). 0 = pas de contrôle de dépassement", 0, 3000, 10);
            _numBedH.Value = _cfg.BedHeight;

            // ---- Démarrage du cycle (déplacé depuis l'onglet Travail : réglage de poste, rarement modifié) ----
            var gStart = Group(tCfg, GrpStart, "Démarrage du cycle");
            Label(gStart, "Le travail démarre depuis :");
            _optStartCurrent = Option(gStart, OptStartCurrent, "la position actuelle de la tête", _indent);
            _optStartOrigin = Option(gStart, OptStartOrigin, "l'origine définie (touche Origin)", _indent);
            _optStartMachine = Option(gStart, OptStartMachine, "le zéro machine (coordonnées absolues)", _indent);
            Label(gStart, "Point de la pièce placé sous la tête :");
            _anchorGrid = new AnchorGrid { Selected = Math.Max(0, Math.Min(8, _cfg.DefaultAnchor)) };
            _anchorGrid.SelectionChanged += (s, e) => { UpdateStartHint(); ScheduleConfigSave(); };
            var wfh = (IPropertyManagerPageWindowFromHandle)gStart.AddControl2(GridAnchor,
                (short)swPropertyManagerPageControlType_e.swControlType_WindowFromHandle, "", _indent, _ctlOpts,
                "Grille comme RDWorks : point de la pièce qui se trouve sous la tête laser au démarrage");
            wfh.Height = _anchorGrid.Height;
            wfh.SetWindowHandlex64(_anchorGrid.Handle.ToInt64());
            _hostTab[_anchorGrid] = TabCfg;
            _lblStartHint = Label(gStart, "");

            var gPaths = Group(tCfg, GrpCfgPaths, "Dossier des programmes .rd");
            _txtCfgFolder = (IPropertyManagerPageTextbox)gPaths.AddControl2(TxtCfgFolder,
                (short)swPropertyManagerPageControlType_e.swControlType_Textbox, "Dossier .rd", _left, _ctlOpts,
                "Cliquez un dossier ci-dessous, ou collez un chemin. Vide = dossier de la pièce.");
            _txtCfgFolder.Text = _cfg.SaveFolder ?? "";
            _treeFolder = new FolderTree(null, 150);
            _treeFolder.PathChosen += p => SetPathFromTree(_txtCfgFolder, p);
            Host(gPaths, HostTreeFolder, _treeFolder, "Cliquez le dossier où enregistrer les .rd (ex. la clé USB)", TabCfg);
            _lblFolderHint = Label(gPaths, "");

            var gLibP = Group(tCfg, GrpCfgLib, "Fichier bibliothèque de matériaux");
            _txtCfgLib = (IPropertyManagerPageTextbox)gLibP.AddControl2(TxtCfgLib,
                (short)swPropertyManagerPageControlType_e.swControlType_Textbox, "Bibliothèque", _left, _ctlOpts,
                "Vide = " + MaterialLibrary.DefaultPath + ". Un dossier réseau partage la bibliothèque entre les postes.");
            _txtCfgLib.Text = _cfg.LibraryPath ?? "";
            _treeLib = new FolderTree("*.json", 150);
            _treeLib.PathChosen += p => SetPathFromTree(_txtCfgLib,
                p.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? p : Path.Combine(p, "materials.json"));
            Host(gLibP, HostTreeLib, _treeLib, "Cliquez un fichier .json, ou un dossier (materials.json y sera créé)", TabCfg);
            _lblLibHint = Label(gLibP, "");

            var gCfgAct = Group(tCfg, GrpCfgAct, "Réglages et aide");
            _lblCfg = Label(gCfgAct, "Enregistrement automatique à chaque modification.");
            Host(gCfgAct, HostCfgBar, new ButtonBar(new[]
            {
                new BarButton("Ouvrir le dossier", "Ouvre " + Path.GetDirectoryName(LaserConfig.ConfigPath), () => Click(BtnCfgOpen)),
                new BarButton("Valeurs d'usine", "Remet les réglages par défaut (cliquer deux fois pour confirmer)", () => Click(BtnCfgReset))
            }, new[]
            {
                new BarButton("Aide : mode d'emploi de LaserRD", "Ouvre l'aide dans le navigateur : onglets, champs, démarche pas à pas avec le kerf", () => Click(BtnHelp), true)
            }), "Réglages et aide", TabCfg);
            UpdatePathHints();

            // ---- Valeurs initiales ----
            (_cfg.StartMode == 0 ? _optStartCurrent : _cfg.StartMode == 1 ? _optStartOrigin : _optStartMachine).Checked = true;
            UpdateStartHint();
            _lblCorner.Caption = CornerText();
            RefreshCombo(_lastMaterial);
            ApplyMaterial(Math.Max(0, Math.Min(_lastMaterial, _lib.Materials.Count - 1)));
            LoadEditor(Math.Max(0, Math.Min(_lastMaterial, _lib.Materials.Count - 1)));
            _st = StateFor(_app.ActiveDoc as IModelDoc2);
            ShowTrace(CurTrace);
            RefreshTraceCombo();
            Log.Write("Panneau : construit");
            // UpdateEnables() est appelé dans AfterActivation : on ne grise pas de contrôle avant l'affichage
        }

        // ---- Petites fabriques de contrôles ----
        /// <summary>Insère un contrôle Windows Forms dans un groupe du panneau.</summary>
        private void Host(IPropertyManagerPageGroup g, int id, Control c, string tip, int tab)
        {
            var w = (IPropertyManagerPageWindowFromHandle)g.AddControl2(id,
                (short)swPropertyManagerPageControlType_e.swControlType_WindowFromHandle, "", _left, _ctlOpts, tip);
            w.Height = c.Height;
            w.SetWindowHandlex64(c.Handle.ToInt64());
            _hosted.Add(c);
            _hostTab[c] = tab;
        }

        /// <summary>Clic d'un bouton Windows Forms : même traitement qu'un bouton du panneau.</summary>
        private void Click(int id)
        {
            if (_active) OnButtonPress(id);
        }

        private IPropertyManagerPageGroup Group(IPropertyManagerPageTab tab, int id, string caption)
            => (IPropertyManagerPageGroup)tab.AddGroupBox(id, caption, _grpOpts);

        private IPropertyManagerPageLabel Label(IPropertyManagerPageGroup g, string text)
            => (IPropertyManagerPageLabel)g.AddControl2(_labelId++, (short)swPropertyManagerPageControlType_e.swControlType_Label, text, _left, _ctlOpts, "");

        private IPropertyManagerPageNumberbox Number(IPropertyManagerPageGroup g, int id, string tip, double min, double max, double inc)
        {
            var nb = (IPropertyManagerPageNumberbox)g.AddControl2(id, (short)swPropertyManagerPageControlType_e.swControlType_Numberbox, tip, _indent, _ctlOpts, tip);
            nb.SetRange2((int)swNumberboxUnitType_e.swNumberBox_UnitlessDouble, min, max, true, inc, inc * 10, inc / 10);
            return nb;
        }

        private IPropertyManagerPageNumberbox Integer(IPropertyManagerPageGroup g, int id, string tip, int min, int max)
        {
            var nb = (IPropertyManagerPageNumberbox)g.AddControl2(id, (short)swPropertyManagerPageControlType_e.swControlType_Numberbox, tip, _indent, _ctlOpts, tip);
            nb.SetRange2((int)swNumberboxUnitType_e.swNumberBox_UnitlessInteger, min, max, true, 1, 1, 1);
            nb.Value = min;
            return nb;
        }

        private IPropertyManagerPageOption Option(IPropertyManagerPageGroup g, int id, string caption, short align)
            => (IPropertyManagerPageOption)g.AddControl2(id, (short)swPropertyManagerPageControlType_e.swControlType_Option, caption, align, _ctlOpts, caption);

        private IPropertyManagerPageCheckbox Check(IPropertyManagerPageGroup g, int id, string caption, string tip)
            => (IPropertyManagerPageCheckbox)g.AddControl2(id, (short)swPropertyManagerPageControlType_e.swControlType_Checkbox, caption, _left, _ctlOpts, tip);

        private IPropertyManagerPageSelectionbox SelBox(IPropertyManagerPageGroup g, int id, string caption, string tip, int mark,
            short height, bool single, swUserPreferenceIntegerValue_e color, params swSelectType_e[] filters)
        {
            var sb = (IPropertyManagerPageSelectionbox)g.AddControl2(id,
                (short)swPropertyManagerPageControlType_e.swControlType_Selectionbox, caption, _left, _ctlOpts, tip);
            sb.SingleEntityOnly = single;
            sb.AllowMultipleSelectOfSameEntity = false;
            sb.Mark = mark;
            sb.Height = height;
            sb.SetSelectionColor(true, (int)color);
            sb.SetSelectionFilters(filters);
            return sb;
        }

        // --------------------------------------------------------------------
        //  État de l'interface
        // --------------------------------------------------------------------
        private StartMode Start => _optStartCurrent.Checked ? StartMode.CurrentPosition
                                 : _optStartOrigin.Checked ? StartMode.UserOrigin : StartMode.MachineZero;
        private Anchor AnchorPoint => (Anchor)(_anchorGrid?.Selected ?? 0);

        /// <summary>Grise les réglages inutiles pour le type de travail et l'origine choisis.</summary>
        private void UpdateEnables()
        {
            bool eng = _optEngrave.Checked, cut = !eng;
            Enable(_numSpeed, cut); Enable(_numPower, cut); Enable(_numMinPower, cut);
            Enable(_numKerf, cut); Enable(_optOut, cut); Enable(_optIn, cut); Enable(_optOn, cut); Enable(_chkHoles, cut);
            Enable(_numPasses, cut);
            Enable(_numEngSpeed, eng); Enable(_numEngPower, eng); Enable(_numEngStep, eng); Enable(_numEngPasses, eng); Enable(_chkEngOutline, eng);
            UpdateStartHint();
            // Divulgation progressive : seul le groupe de réglages utile au tracé courant est affiché
            Defer(() =>
            {
                bool e2 = _optEngrave.Checked;
                try { if (_gCut != null) _gCut.Visible = !e2; if (_gEng != null) _gEng.Visible = e2; }
                catch (Exception ex) { Log.Write("Groupes : " + ex.Message); }
            });
        }

        private static void Enable(object ctl, bool on)
        {
            try { ((IPropertyManagerPageControl)ctl).Enabled = on; } catch { }
        }

        // --------------------------------------------------------------------
        //  Bibliothèque
        // --------------------------------------------------------------------
        /// <summary>Remplit les deux listes de matériaux (onglet Travail et onglet Bibliothèque).</summary>
        private void RefreshCombo(int select)
        {
            select = Math.Max(0, Math.Min(select, _lib.Materials.Count - 1));
            foreach (var cmb in new[] { _cmbMat, _cmbLib })
            {
                if (cmb == null) continue;
                cmb.Clear();
                if (_lib.Materials.Count == 0) continue;
                cmb.AddItems(_lib.Materials.Select(m => m.DisplayName).ToArray());
                cmb.CurrentSelection = (short)select;
            }
        }

        /// <summary>Onglet Travail : recopie les conditions du matériau choisi.</summary>
        private void ApplyMaterial(int index)
        {
            if (index < 0 || index >= _lib.Materials.Count) return;
            _lastMaterial = index;
            ShowParams(_lib.Materials[index]);
        }

        /// <summary>Affiche des conditions de découpe et de gravure dans l'onglet Travail.</summary>
        private void ShowParams(Material m)
        {
            _numSpeed.Value = m.Speed;
            _numPower.Value = m.Power;
            _numMinPower.Value = m.MinPower;
            _numKerf.Value = m.Kerf;
            _optOut.Checked = m.Side == KerfSide.Out;
            _optIn.Checked = m.Side == KerfSide.In;
            _optOn.Checked = m.Side == KerfSide.On;
            _numEngSpeed.Value = m.EngraveSpeedOrDefault;
            _numEngPower.Value = m.EngravePowerOrDefault;
            _numEngStep.Value = m.EngraveStepOrDefault;
            _numPasses.Value = m.CutPassesOrDefault;
            _numEngPasses.Value = m.EngravePassesOrDefault;
        }

        /// <summary>Onglet Bibliothèque : affiche toutes les caractéristiques d'un matériau.</summary>
        private void LoadEditor(int index)
        {
            if (index < 0 || index >= _lib.Materials.Count) return;
            ShowInEditor(_lib.Materials[index]);
        }

        private void ShowInEditor(Material m) => ShowInEditor(m, false);

        private void ShowInEditor(Material m, bool dirty)
        {
            _suppress = true;
            try { FillEditor(m); }
            finally { _suppress = false; }
            SetDirty(dirty);
        }

        /// <summary>Indique si l'éditeur contient des modifications non enregistrées (retour visuel permanent).</summary>
        private void SetDirty(bool dirty)
        {
            _libDirty = dirty;
            LibInfo(dirty ? "● Modifications non enregistrées." : "✓ Aucune modification en attente.");
        }

        private void FillEditor(Material m)
        {
            _txtName.Text = m.Name;
            _numThick.Value = m.Thickness;
            _lSpeed.Value = m.Speed;
            _lPower.Value = m.Power;
            _lMinPower.Value = m.MinPower;
            _lKerf.Value = m.Kerf;
            _lOut.Checked = m.Side == KerfSide.Out;
            _lIn.Checked = m.Side == KerfSide.In;
            _lOn.Checked = m.Side == KerfSide.On;
            _lPasses.Value = m.CutPassesOrDefault;
            _lEngSpeed.Value = m.EngraveSpeedOrDefault;
            _lEngPower.Value = m.EngravePowerOrDefault;
            _lEngStep.Value = m.EngraveStepOrDefault;
            _lEngPasses.Value = m.EngravePassesOrDefault;
        }

        /// <summary>Matériau tel qu'il est saisi dans l'onglet Bibliothèque.</summary>
        private Material EditorMaterial() => new Material
        {
            Name = string.IsNullOrWhiteSpace(_txtName.Text) ? "Sans nom" : _txtName.Text.Trim(),
            Thickness = _numThick.Value,
            Speed = _lSpeed.Value,
            Power = _lPower.Value,
            MinPower = _lMinPower.Value,
            Kerf = _lKerf.Value,
            KerfSide = _lOut.Checked ? "out" : _lIn.Checked ? "in" : "on",
            CutPasses = Math.Max(1, (int)Math.Round(_lPasses.Value)),
            EngraveSpeed = _lEngSpeed.Value,
            EngravePower = _lEngPower.Value,
            EngraveStep = _lEngStep.Value,
            EngravePasses = Math.Max(1, (int)Math.Round(_lEngPasses.Value))
        };

        private KerfSide CurrentSide => _optOut.Checked ? KerfSide.Out : _optIn.Checked ? KerfSide.In : KerfSide.On;

        private Material SelectedWorkMaterial()
        {
            int i = _cmbMat.CurrentSelection;
            return i >= 0 && i < _lib.Materials.Count ? _lib.Materials[i] : null;
        }

        /// <summary>Conditions de l'onglet Travail (matériau choisi + réglages éventuellement modifiés).</summary>
        private Material CurrentMaterial()
        {
            var sel = SelectedWorkMaterial();
            return new Material
            {
                Name = sel?.Name ?? "Sans nom",
                Thickness = sel?.Thickness ?? 0,
                Speed = _numSpeed.Value,
                Power = _numPower.Value,
                MinPower = _numMinPower.Value,
                Kerf = _numKerf.Value,
                KerfSide = Material.SideToString(CurrentSide),
                EngraveSpeed = _numEngSpeed.Value,
                EngravePower = _numEngPower.Value,
                EngraveStep = _numEngStep.Value,
                CutPasses = Math.Max(1, (int)Math.Round(_numPasses.Value)),
                EngravePasses = Math.Max(1, (int)Math.Round(_numEngPasses.Value))
            };
        }

        private bool SaveLibrary()
        {
            try { _lib.Save(_cfg.LibraryPathOrDefault); return true; }
            catch (Exception ex)
            {
                string t = "Erreur d'écriture de la bibliothèque : " + ex.Message;
                Info(t); LibInfo(t); return false;
            }
        }

        private void LibInfo(string text)
        {
            if (_lblLib != null) _lblLib.Caption = text.Length > 200 ? text.Substring(0, 200) + "..." : text;
        }

        // --------------------------------------------------------------------
        //  Tracés (calques)
        // --------------------------------------------------------------------
        private Trace CurTrace => _st.Traces[Math.Max(0, Math.Min(_st.Cur, _st.Traces.Count - 1))];

        private DocState StateFor(IModelDoc2 doc)
        {
            string key = "";
            try { key = doc == null ? "" : (doc.GetPathName() is string p && p.Length > 0 ? p : doc.GetTitle()) ?? ""; } catch { }
            if (_states.TryGetValue(key, out var st) && st.Traces.Count > 0) return st;
            // Nouveau document : deux tracés comme avant (gravure, découpe), découpe sélectionnée
            var m = SelectedWorkMaterial() ?? (_lib.Materials.Count > 0 ? _lib.Materials[0] : new Material());
            st = new DocState { Cur = 1 };
            st.Traces.Add(new Trace { Name = "Gravure", Engrave = true, Params = m.Clone(), Outline = _lastOutline });
            st.Traces.Add(new Trace { Name = "Découpe", Engrave = false, Params = m.Clone() });
            _states[key] = st;
            return st;
        }

        private void RefreshTraceCombo()
        {
            _suppress = true;
            try
            {
                _cmbTrace.Clear();
                _cmbTrace.AddItems(_st.Traces.Select((t, i) => t.Caption(i)).ToArray());
                _cmbTrace.CurrentSelection = (short)_st.Cur;
            }
            finally { _suppress = false; }
        }

        /// <summary>Affiche le type et les paramètres d'un tracé (sans toucher à la sélection).</summary>
        private void ShowTrace(Trace t)
        {
            _suppress = true;
            try
            {
                _optCut.Checked = !t.Engrave;
                _optEngrave.Checked = t.Engrave;
                ShowParams(t.Params);
                _chkEngOutline.Checked = t.Outline;
                _chkHoles.Checked = t.InvertHoles;
                _txtTrace.Text = t.Name;
                int mi = _lib.Materials.FindIndex(x => string.Equals(x.Name, t.Params.Name, StringComparison.OrdinalIgnoreCase)
                                                       && Math.Abs(x.Thickness - t.Params.Thickness) < 1e-6);
                if (mi >= 0) _cmbMat.CurrentSelection = (short)mi;
            }
            finally { _suppress = false; }
        }

        /// <summary>Range dans le tracé ce qui est affiché (type, paramètres et, si demandé, les entités sélectionnées).</summary>
        private void StoreUi(Trace t, bool withSelection)
        {
            t.Engrave = _optEngrave.Checked;
            t.Params = CurrentMaterial();
            t.Outline = _chkEngOutline.Checked;
            t.InvertHoles = _chkHoles.Checked;
            if (withSelection) t.Refs = CollectRefs(MarkTrace);
        }

        private ISelectionMgr SelMgr => (_app.ActiveDoc as IModelDoc2)?.SelectionManager as ISelectionMgr;

        private List<object> CollectRefs(int mark)
        {
            var res = new List<object>();
            var doc = _app.ActiveDoc as IModelDoc2;
            var sel = SelMgr;
            if (doc == null || sel == null) return res;
            int n = sel.GetSelectedObjectCount2(-1);
            for (int i = 1; i <= n; i++)
            {
                if (sel.GetSelectedObjectMark(i) != mark) continue;
                object o = sel.GetSelectedObject6(i, -1);
                if (o == null) continue;
                try { object r = doc.Extension.GetPersistReference3(o); if (r != null) res.Add(r); }
                catch (Exception ex) { Log.Write("Référence persistante : " + ex.Message); }
            }
            return res;
        }

        private List<object> Resolve(IEnumerable<object> refs, List<string> warnings)
        {
            var res = new List<object>();
            var doc = _app.ActiveDoc as IModelDoc2;
            if (doc == null) return res;
            int lost = 0;
            foreach (var r in refs)
            {
                object o = null;
                try { int err; o = doc.Extension.GetObjectByPersistReference3(r, out err); }
                catch (Exception ex) { Log.Write("Résolution : " + ex.Message); }
                if (o != null) res.Add(o); else lost++;
            }
            if (lost > 0) warnings?.Add(lost + " entité(s) introuvable(s) : supprimée(s) ou modifiée(s) dans le modèle ?");
            return res;
        }

        private int CountMark(int mark)
        {
            var sel = SelMgr;
            if (sel == null) return 0;
            int n = sel.GetSelectedObjectCount2(-1), c = 0;
            for (int i = 1; i <= n; i++) if (sel.GetSelectedObjectMark(i) == mark) c++;
            return c;
        }

        /// <summary>Retire de la sélection les entités d'une zone (les autres zones ne bougent pas).</summary>
        private void ClearMark(int mark)
        {
            var sel = SelMgr;
            if (sel == null) return;
            for (int i = sel.GetSelectedObjectCount2(-1); i >= 1; i--)
                if (sel.GetSelectedObjectMark(i) == mark) sel.DeSelect2(i, -1);
        }

        /// <summary>Sélectionne des entités avec la marque d'une zone : elles apparaissent dans cette zone.</summary>
        private void SelectObjects(IEnumerable<object> objs, int mark)
        {
            var sel = SelMgr;
            if (sel == null) return;
            var data = sel.CreateSelectData();
            data.Mark = mark;
            foreach (var o in objs)
            {
                try
                {
                    if (o is IFeature f) f.Select2(true, mark);
                    else if (o is ISketchSegment sg) sg.Select4(true, data);
                    else if (o is IEntity e) e.Select4(true, data);
                }
                catch (Exception ex) { Log.Write("Re-sélection : " + ex.Message); }
            }
        }

        /// <summary>Exécute une action juste après l'évènement en cours (jamais pendant un appel du PropertyManager).</summary>
        private void Defer(Action a)
        {
            var t = new System.Windows.Forms.Timer { Interval = 50 };
            t.Tick += (s, e) =>
            {
                t.Stop(); t.Dispose();
                try { if (_active) a(); }
                catch (Exception ex) { Log.Write("Tracés : " + ex); Info("Erreur : " + ex.Message); }
            };
            t.Start();
        }

        private void SwitchTrace(int to)
        {
            if (to < 0 || to >= _st.Traces.Count || to == _st.Cur) return;
            StoreUi(CurTrace, true);
            ClearMark(MarkTrace);
            _st.Cur = to;
            ShowTrace(CurTrace);
            SelectObjects(Resolve(CurTrace.Refs, null), MarkTrace);
            RefreshTraceCombo();
            UpdateEnables();
        }

        private void AddTrace()
        {
            StoreUi(CurTrace, true);
            ClearMark(MarkTrace);
            var t = new Trace
            {
                Name = "Tracé " + (_st.Traces.Count + 1),
                Engrave = CurTrace.Engrave,
                Params = CurTrace.Params.Clone(),
                Outline = CurTrace.Outline,
                InvertHoles = CurTrace.InvertHoles
            };
            _st.Traces.Add(t);
            _st.Cur = _st.Traces.Count - 1;
            ShowTrace(t);
            RefreshTraceCombo();
            UpdateEnables();
            Info("Nouveau tracé : choisissez son type, puis sélectionnez ses contours ou surfaces.");
        }

        private void DeleteTrace()
        {
            if (_st.Traces.Count <= 1) { Info("Il faut garder au moins un tracé."); return; }
            string n = CurTrace.Name;
            ClearMark(MarkTrace);
            _st.Traces.RemoveAt(_st.Cur);
            _st.Cur = Math.Max(0, Math.Min(_st.Cur, _st.Traces.Count - 1));
            ShowTrace(CurTrace);
            SelectObjects(Resolve(CurTrace.Refs, null), MarkTrace);
            RefreshTraceCombo();
            UpdateEnables();
            Info("Tracé supprimé : " + n);
        }

        /// <summary>À l'ouverture du panneau : remet la face de projection et les entités du tracé courant.</summary>
        private void RestoreSelections()
        {
            if (_st.ProjRef != null && CountMark(MarkFace) == 0) SelectObjects(Resolve(new[] { _st.ProjRef }, null), MarkFace);
            if (CurTrace.Refs.Count > 0 && CountMark(MarkTrace) == 0) SelectObjects(Resolve(CurTrace.Refs, null), MarkTrace);
            _ready = true;
        }

        /// <summary>Mémorise tout de suite les paramètres affichés dans le tracé courant (jamais pendant la fermeture).</summary>
        private void KeepParams()
        {
            if (!_active || _suppress || _st == null) return;
            try { StoreUi(CurTrace, false); } catch (Exception ex) { Log.Write("KeepParams : " + ex.Message); }
        }

        // --------------------------------------------------------------------
        //  Configuration
        // --------------------------------------------------------------------
        /// <summary>Rappel, dans l'onglet Travail, des réglages de la Configuration qui changent le résultat.</summary>
        private string CornerText() =>
            "Départ : " + StartName() + " · " + _cfg.Controller + (_cfg.Orientation == 0 ? "" : " · " + _cfg.OrientationName)
            + " (modifiable dans Configuration)";

        private string StartName()
        {
            int m = _cfg.StartMode;
            string a = AnchorNames[Math.Max(0, Math.Min(8, _cfg.DefaultAnchor))].ToLowerInvariant();
            return m == 0 ? "position de la tête, " + a : m == 1 ? "origine définie, " + a : "zéro machine";
        }

        private void UpdateStartHint()
        {
            if (_lblStartHint == null || _optStartMachine == null) return;
            bool abs = _optStartMachine.Checked;
            if (_anchorGrid != null) _anchorGrid.Enabled = !abs;
            _lblStartHint.Caption = abs ? "Zéro machine : la grille ne sert pas (coordonnées absolues)."
                : "Pensez au Cadre (Frame) avant de lancer.";
        }

        /// <summary>Enregistrement automatique : relancé à chaque modification, exécuté 0,8 s après la dernière.</summary>
        private void ScheduleConfigSave()
        {
            if (!_active || _suppress) return;
            if (_cfgTimer == null)
            {
                _cfgTimer = new System.Windows.Forms.Timer { Interval = 800 };
                _cfgTimer.Tick += (s, e) =>
                {
                    _cfgTimer.Stop();
                    try { if (_active) SaveConfig(); }
                    catch (Exception ex) { Log.Write("Configuration : " + ex); CfgInfo("Erreur : " + ex.Message); }
                };
            }
            _cfgTimer.Stop();
            _cfgTimer.Start();
            CfgInfo("Modification en cours...");
        }

        private void CfgInfo(string text)
        {
            if (_lblCfg != null) _lblCfg.Caption = text.Length > 200 ? text.Substring(0, 200) + "..." : text;
        }

        /// <summary>Un clic dans l'explorateur intégré remplit le champ correspondant.</summary>
        private void SetPathFromTree(IPropertyManagerPageTextbox box, string path)
        {
            if (!_active) return;
            box.Text = path;
            ScheduleConfigSave();
        }

        /// <summary>Vérifie un chemin de bibliothèque : vide, ou fichier .json dans un dossier existant.</summary>
        private static bool LibPathValid(string p) =>
            p.Length == 0 || (p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                              && Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(p)) ?? ""));

        /// <summary>Indications sous les chemins : ce qui sera réellement utilisé.</summary>
        private void UpdatePathHints()
        {
            string f = (_txtCfgFolder?.Text ?? "").Trim().Trim('"');
            if (_lblFolderHint != null)
                _lblFolderHint.Caption = f.Length == 0 ? "Vide : dossier de la pièce."
                    : Directory.Exists(f) ? "✓ Dossier valide." : "⚠ Dossier introuvable (créé au 1er enregistrement).";
            string l = (_txtCfgLib?.Text ?? "").Trim().Trim('"');
            if (_lblLibHint != null)
            {
                bool ok = false;
                try { ok = LibPathValid(l); } catch { }
                _lblLibHint.Caption = l.Length == 0 ? "Vide : bibliothèque personnelle (AppData)."
                    : !ok ? "⚠ Chemin non retenu : choisir un fichier .json dans un dossier existant."
                    : File.Exists(l) ? "✓ Fichier utilisé." : "✓ Nouveau fichier : la bibliothèque actuelle y sera copiée.";
            }
        }

        private void SaveConfig()
        {
            string oldLib = Path.GetFullPath(_cfg.LibraryPathOrDefault);
            int c = _cmbCtl.CurrentSelection;
            _cfg.Controller = c >= 0 && c < Controllers.Names.Length ? Controllers.Names[c] : "RDC6442G";
            _cfg.SaveFolder = (_txtCfgFolder.Text ?? "").Trim().Trim('"');
            string lib = (_txtCfgLib.Text ?? "").Trim().Trim('"');
            bool libOk = false;
            try { libOk = LibPathValid(lib); } catch { }
            if (libOk) _cfg.LibraryPath = lib;     // un chemin incomplet (en cours de saisie) n'est pas retenu
            _cfg.Orientation = _corTR.Checked ? 1 : _corBL.Checked ? 2 : _corBR.Checked ? 3 : 0;
            _cfg.DefaultAnchor = Math.Max(0, Math.Min(8, _anchorGrid?.Selected ?? _cfg.DefaultAnchor));
            _cfg.StartMode = (int)Start;
            _cfg.BedWidth = _numBedW.Value;
            _cfg.BedHeight = _numBedH.Value;
            _cfg.Save();

            // Changement de bibliothèque : on lit le fichier s'il existe, sinon on y recopie la bibliothèque actuelle
            string msg = "✓ Réglages enregistrés à " + DateTime.Now.ToString("HH:mm:ss") + ".";
            string newLib = Path.GetFullPath(_cfg.LibraryPathOrDefault);
            if (!string.Equals(oldLib, newLib, StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(newLib)) { _lib = MaterialLibrary.Load(newLib); msg += " Bibliothèque chargée."; }
                else { _lib.Save(newLib); msg += " Bibliothèque copiée dans le nouveau fichier."; }
                RefreshCombo(0); ApplyMaterial(0); LoadEditor(0); KeepParams();
            }
            if (_cfg.SaveFolder.Length > 0) _txtFolder.Text = _cfg.SaveFolder;
            _lblCorner.Caption = CornerText();
            UpdatePathHints();
            CfgInfo(msg);
            Log.Write(msg + " " + LaserConfig.ConfigPath);
        }

        /// <summary>Chemin de l'aide : copiée à côté de la DLL (bin\Release\Aide) ; sinon dans les sources.</summary>
        public static string HelpPath
        {
            get
            {
                string dir = Path.GetDirectoryName(typeof(LaserPage).Assembly.Location) ?? "";
                string p = Path.Combine(dir, "Aide", "LaserRD_aide.html");
                if (File.Exists(p)) return p;
                string src = Path.GetFullPath(Path.Combine(dir, "..", "..", "Aide", "LaserRD_aide.html"));
                return File.Exists(src) ? src : p;
            }
        }

        /// <summary>Ouvre l'aide dans le navigateur par défaut (processus séparé : aucune fenêtre modale dans SolidWorks).</summary>
        private void OpenHelp()
        {
            string p = HelpPath;
            if (!File.Exists(p)) { CfgInfo("⚠ Aide introuvable : " + p); return; }
            Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
            CfgInfo("Aide ouverte dans le navigateur.");
        }

        private void ResetConfig()
        {
            var d = new LaserConfig();
            _suppress = true;
            try
            {
                _cmbCtl.CurrentSelection = 0;
                _txtCfgFolder.Text = d.SaveFolder;
                _txtCfgLib.Text = d.LibraryPath;
                _corTL.Checked = true;
                _optStartMachine.Checked = true;
                if (_anchorGrid != null) _anchorGrid.Selected = d.DefaultAnchor;
                _numBedW.Value = d.BedWidth;
                _numBedH.Value = d.BedHeight;
            }
            finally { _suppress = false; }
            SaveConfig();
            CfgInfo("✓ Valeurs d'usine rétablies.");
        }

        // --------------------------------------------------------------------
        //  Export
        // --------------------------------------------------------------------
        /// <summary>Résultat du calcul d'un tracé.</summary>
        private class TraceJob
        {
            public Trace T; public int Index; public List<Polyline2D> Paths; public string Summary;
        }

        private void Export()
        {
            Log.Write("Export : début");
            var doc = _app.ActiveDoc as IModelDoc2;
            if (doc == null) { Info("Aucun document actif."); return; }
            string docPath = doc.GetPathName() ?? "";
            var sel = (ISelectionMgr)doc.SelectionManager;

            // Le tracé affiché prend ses entités dans la zone de sélection ; les autres sont mémorisés
            StoreUi(CurTrace, true);
            RefreshTraceCombo();

            IFace2 face = null;
            IRefPlane refPlane = null;
            int count = sel.GetSelectedObjectCount2(-1);
            for (int i = 1; i <= count; i++)
            {
                if (sel.GetSelectedObjectMark(i) != MarkFace) continue;
                object o = sel.GetSelectedObject6(i, -1);
                if (o is IFace2 f) face = f;
                else if (o is IFeature ft && ft.GetSpecificFeature2() is IRefPlane rp) refPlane = rp;
            }
            if (face == null && refPlane == null) { Info("Sélectionnez d'abord une face plane ou un plan de projection."); return; }
            _st.ProjRef = CollectRefs(MarkFace).FirstOrDefault() ?? _st.ProjRef;

            var plane = face != null ? ProjectionPlane.FromFace(face) : ProjectionPlane.FromRefPlane(refPlane);
            var ex = new GeometryExtractor(_app);

            // Aucun tracé rempli : comme avant, on découpe le contour de la face de projection
            bool anyEnt = _st.Traces.Any(t => t.Refs.Count > 0);
            Trace defaultCut = null;
            if (!anyEnt)
            {
                defaultCut = _st.Traces.FirstOrDefault(t => !t.Engrave);
                if (face == null || defaultCut == null)
                {
                    Info("Sélectionnez les contours ou surfaces d'au moins un tracé.");
                    Popup("Aucun tracé ne contient d'entité : choisissez un tracé, son type de travail, puis sélectionnez ses contours (découpe) " +
                          "ou ses surfaces / traits (gravure).", true);
                    return;
                }
            }

            // Ordre d'exécution : toutes les gravures, puis toutes les découpes (la pièce ne tombe qu'à la fin),
            // dans l'ordre de la liste à l'intérieur de chaque type
            var order = _st.Traces.Select((t, i) => new { t, i }).OrderBy(x => x.t.Engrave ? 0 : 1).ThenBy(x => x.i).ToList();
            var jobs = new List<TraceJob>();
            int open = 0;
            foreach (var x in order)
            {
                List<object> objs = x.t == defaultCut ? new List<object> { face } : Resolve(x.t.Refs, ex.Warnings);
                if (objs.Count == 0) continue;
                string summary;
                var paths = x.t.Engrave ? EngravePaths(objs, plane, ex, x.t, out summary)
                                        : CutPaths(objs, plane, ex, x.t, out summary, ref open);
                Log.Write("Tracé " + x.t.Name + " : " + summary);
                if (paths.Count > 0) jobs.Add(new TraceJob { T = x.t, Index = x.i, Paths = paths, Summary = summary });
                else ex.Warnings.Add("Tracé « " + x.t.Name + " » : aucune géométrie exploitable.");
            }
            if (jobs.Count == 0) { Info("Aucune géométrie exploitable."); Popup("Aucune géométrie exploitable.\n" + string.Join("\n", ex.Warnings.Distinct()), true); return; }

            // Même transformation pour tous les calques : ils restent alignés
            var bounds = Geometry2D.Bounds(jobs.SelectMany(j => j.Paths));
            var tr = RuidaWriter.MachineTransform(bounds, _cfg.MirrorX, _cfg.MirrorY, Start, AnchorPoint);
            var layers = new List<RuidaLayer>();
            foreach (var j in jobs)
            {
                var m = j.T.Params;
                bool eng = j.T.Engrave;
                int passes = eng ? m.EngravePassesOrDefault : m.CutPassesOrDefault;
                layers.Add(new RuidaLayer
                {
                    SpeedMmPerS = eng ? m.EngraveSpeedOrDefault : m.Speed,
                    MaxPowerPercent = eng ? m.EngravePowerOrDefault : m.Power,
                    MinPowerPercent = eng ? m.EngravePowerOrDefault : (m.MinPower > 0 ? m.MinPower : m.Power),
                    Color = Palette[j.Index % Palette.Length],
                    // Passes multiples : le calque complet est répété
                    Paths = Enumerable.Repeat(RuidaWriter.Transform(j.Paths, tr), passes).SelectMany(p => p).ToList()
                });
            }
            Log.Write("Export : " + layers.Count + " calque(s) calculé(s)");

            // Dossier et nom saisis dans le panneau : AUCUNE fenêtre modale pendant que le panneau est ouvert
            string folder = (_txtFolder.Text ?? "").Trim().Trim('"');
            if (folder.Length == 0) folder = DefaultFolder(docPath);
            string name = (_txtFile.Text ?? "").Trim();
            bool hasEng = jobs.Any(j => j.T.Engrave), hasCut = jobs.Any(j => !j.T.Engrave);
            if (name.Length == 0) name = DefaultFileName(docPath, hasEng && hasCut ? 2 : hasEng ? 1 : 0, jobs.Last().T.Params);
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (!name.EndsWith(".rd", StringComparison.OrdinalIgnoreCase)) name += ".rd";
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, name);
            _lastFolder = folder;

            Log.Write("Export : écriture de " + file);
            string tmp = file + ".tmp";
            new RuidaWriter(_cfg.Magic) { Start = Start }.Save(tmp, layers);
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            if (_chkSvg.Checked)
            {
                var all = layers.SelectMany(l => l.Paths).ToList();
                File.WriteAllText(Path.ChangeExtension(file, ".svg"), RuidaWriter.ToSvg(all));
            }
            Log.Write("Export : terminé");

            string msg = string.Format("Programme enregistré :\n{0}\n\nDimensions : {1:0.0} x {2:0.0} mm\nCalques (ordre d'exécution) :",
                file, bounds[2] - bounds[0], bounds[3] - bounds[1]);
            int k = 0;
            foreach (var j in jobs) msg += "\n" + (++k) + ". " + j.T.Name + " : " + j.Summary;
            msg += "\nOrigine : " + (Start == StartMode.CurrentPosition ? "position actuelle" : Start == StartMode.UserOrigin ? "origine définie" : "zéro machine")
                 + (Start == StartMode.MachineZero ? "" : " (" + AnchorPoint + ")");
            msg += "\nContrôleur : " + _cfg.Controller + ", orientation " + _cfg.OrientationName;
            double jw = bounds[2] - bounds[0], jh = bounds[3] - bounds[1];
            if ((_cfg.BedWidth > 0 && jw > _cfg.BedWidth) || (_cfg.BedHeight > 0 && jh > _cfg.BedHeight))
                msg += string.Format("\nAttention : le travail ({0:0} x {1:0} mm) dépasse la zone de travail ({2:0} x {3:0} mm).", jw, jh, _cfg.BedWidth, _cfg.BedHeight);
            if (_chkSvg.Checked) msg += "\nAperçu .svg enregistré.";
            if (open > 0) msg += "\nAttention : " + open + " contour(s) ouvert(s) sans kerf.";
            if (ex.Warnings.Count > 0) msg += "\n" + string.Join("\n", ex.Warnings.Distinct());
            Info(msg);
            _page?.SetMessage3(msg, (int)swPropertyManagerPageMessageVisibility.swImportantMessageBox,
                (int)swPropertyManagerPageMessageExpanded.swMessageBoxExpand, "Programme enregistré");
            Popup(msg, false);
        }

        /// <summary>Gravure d'un tracé : faces remplies de lignes, arêtes / esquisses gravées en trait.</summary>
        private List<Polyline2D> EngravePaths(List<object> objs, ProjectionPlane plane, GeometryExtractor ex, Trace t, out string summary)
        {
            var m = t.Params;
            var res = new List<Polyline2D>();
            int nLines = 0, nFill = 0, nOutline = 0;
            var lineEnt = objs.Where(o => !(o is IFace2)).ToList();
            if (lineEnt.Count > 0)
            {
                var pieces = new List<Polyline2D>();
                foreach (var o in lineEnt) ex.AddEntity(o, plane, pieces);
                var lines = Geometry2D.OrderForCutting(Geometry2D.Chain(pieces, 0.05));
                nLines = lines.Count;
                res.AddRange(lines);
            }
            foreach (var fc in objs.OfType<IFace2>())
            {
                // 1) contours exacts de la face ; 2) remplissage par les contours s'ils sont fermés, sinon par le maillage
                var pieces = new List<Polyline2D>();
                ex.AddEntity(fc, plane, pieces);
                var loops = Geometry2D.Chain(pieces, 0.05);
                bool allClosed = loops.Count > 0 && loops.All(l => l.Closed);
                var fill = allClosed ? Geometry2D.Hatch(loops, m.EngraveStepOrDefault) : new List<Polyline2D>();
                if (fill.Count == 0) fill = Geometry2D.HatchTriangles(ex.FaceTriangles(fc, plane), m.EngraveStepOrDefault);
                nFill += fill.Count;
                res.AddRange(fill);
                if (t.Outline) { nOutline += loops.Count; res.AddRange(loops); }   // contour après le remplissage
            }
            summary = string.Format("gravure, {0} ligne(s) de remplissage + {1} contour(s) + {2} trait(s), pas {3} mm, x {4} passe(s), {5} mm/s, {6} %",
                nFill, nOutline, nLines, m.EngraveStepOrDefault, m.EngravePassesOrDefault, m.EngraveSpeedOrDefault, m.EngravePowerOrDefault);
            return res;
        }

        /// <summary>Découpe d'un tracé : contours raboutés, kerf, trous d'abord.</summary>
        private List<Polyline2D> CutPaths(List<object> objs, ProjectionPlane plane, GeometryExtractor ex, Trace t, out string summary, ref int open)
        {
            var m = t.Params;
            var pieces = new List<Polyline2D>();
            foreach (var o in objs) ex.AddEntity(o, plane, pieces);
            var loops = Geometry2D.Chain(pieces, 0.01);
            open += loops.Count(l => !l.Closed);
            var kerfed = Geometry2D.ApplyKerf(loops, m.Kerf, m.Side, t.InvertHoles);
            summary = string.Format("découpe, {0} contour(s) x {1} passe(s), {2} mm/s, {3} %, kerf {4} {5}",
                loops.Count, m.CutPassesOrDefault, m.Speed, m.Power, m.Kerf, m.KerfSide);
            return Geometry2D.OrderForCutting(kerfed);
        }

        /// <summary>
        /// Compte rendu dans une boîte de message SolidWorks, affichée un instant APRÈS la fin de l'évènement en cours
        /// (jamais de fenêtre bloquante au milieu d'un appel du PropertyManager).
        /// </summary>
        private void Popup(string msg, bool warning)
        {
            var t = new System.Windows.Forms.Timer { Interval = 100 };
            t.Tick += (s, e) =>
            {
                t.Stop(); t.Dispose();
                try
                {
                    Log.Write("Popup : affichage");
                    _app.SendMsgToUser2(msg, (int)(warning ? swMessageBoxIcon_e.swMbWarning : swMessageBoxIcon_e.swMbInformation),
                        (int)swMessageBoxBtn_e.swMbOk);
                    Log.Write("Popup : fermé");
                }
                catch (Exception ex) { Log.Write("Popup : " + ex); }
            };
            t.Start();
        }

        private string DefaultFolder(string docPath)
        {
            if (!string.IsNullOrWhiteSpace(_cfg?.SaveFolder)) return _cfg.SaveFolder.Trim().Trim('"');
            if (_lastFolder != null) return _lastFolder;
            if (docPath.Length > 0) return Path.GetDirectoryName(docPath);
            return Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), "LaserRD");
        }

        private static string DefaultFileName(string docPath, int work, Material m)
        {
            string baseName = docPath.Length > 0 ? Path.GetFileNameWithoutExtension(docPath) : "travail";
            string suffix = work == 0 ? "decoupe" : work == 1 ? "gravure" : "grav-decoupe";
            return baseName + "_" + suffix + "_" + m.Name + "_" + m.Thickness + "mm.rd";
        }

        private void Info(string text)
        {
            if (_lblInfo != null) _lblInfo.Caption = text.Length > 200 ? text.Substring(0, 200) + "..." : text;
        }

        // --------------------------------------------------------------------
        //  Événements du PropertyManager
        // --------------------------------------------------------------------
        public void OnButtonPress(int Id)
        {
            try
            {
                switch (Id)
                {
                    case BtnSave:
                        // L'export (avec sa boîte "Enregistrer sous") est lancé juste APRÈS le retour de cet
                        // évènement : on évite d'ouvrir une fenêtre modale à l'intérieur d'un appel COM de SolidWorks.
                        var t = new System.Windows.Forms.Timer { Interval = 50 };
                        t.Tick += (s, e) =>
                        {
                            t.Stop(); t.Dispose();
                            try { if (_active) Export(); }
                            catch (Exception ex2)
                            {
                                Log.Write("Export : " + ex2);
                                _app.SendMsgToUser2("LaserRD : " + ex2.Message, (int)swMessageBoxIcon_e.swMbStop, (int)swMessageBoxBtn_e.swMbOk);
                            }
                        };
                        t.Start();
                        break;
                    case BtnTraceAdd:
                        Defer(AddTrace);
                        break;
                    case BtnTraceDel:
                        Defer(DeleteTrace);
                        break;
                    case BtnTraceRename:
                        {
                            string nn = (_txtTrace.Text ?? "").Trim();
                            if (nn.Length == 0) { Info("Saisissez un nom de tracé."); break; }
                            CurTrace.Name = nn;
                            StoreUi(CurTrace, true);
                            RefreshTraceCombo();
                        }
                        break;
                    case BtnLibSave:
                        {
                            var m = EditorMaterial();
                            _lib.Upsert(m);
                            if (!SaveLibrary()) break;
                            int k = _lib.Materials.IndexOf(m);
                            RefreshCombo(k);
                            ApplyMaterial(k);
                            SetDirty(false);
                            LibInfo("✓ Enregistré : " + m.Name + " " + m.Thickness + " mm.");
                            Info("Matériau enregistré : " + m.DisplayName);
                        }
                        break;
                    case BtnLibNew:
                        ShowInEditor(new Material { Name = "Nouveau", Thickness = 3, Speed = 20, Power = 60, MinPower = 0, Kerf = 0.15,
                            KerfSide = "out", CutPasses = 1, EngraveSpeed = 200, EngravePower = 15, EngraveStep = 0.1, EngravePasses = 1 }, true);
                        LibInfo("● Nouveau matériau : saisissez ses caractéristiques puis enregistrez.");
                        break;
                    case BtnLibDup:
                        {
                            var d = EditorMaterial();
                            d.Name += " (copie)";
                            ShowInEditor(d, true);
                            LibInfo("● Copie créée : changez le nom ou l'épaisseur puis enregistrez.");
                        }
                        break;
                    case BtnLibFromWork:
                        {
                            var w = CurrentMaterial();
                            w.Name = string.IsNullOrWhiteSpace(_txtName.Text) ? w.Name : _txtName.Text.Trim();
                            w.Thickness = _numThick.Value;
                            ShowInEditor(w, true);
                            LibInfo("● Réglages de l'onglet Travail recopiés (à enregistrer).");
                        }
                        break;
                    case BtnLibDel:
                        {
                            int i = _cmbLib.CurrentSelection;
                            if (i >= 0 && i < _lib.Materials.Count && (DateTime.Now - _confirmDelete).TotalSeconds > 5)
                            {
                                // Prévention d'erreur sans fenêtre modale : un 2e clic dans les 5 s confirme
                                _confirmDelete = DateTime.Now;
                                LibInfo("⚠ Cliquez encore sur « Supprimer » pour supprimer " + _lib.Materials[i].Name + " " + _lib.Materials[i].Thickness + " mm.");
                            }
                            else if (i >= 0 && i < _lib.Materials.Count)
                            {
                                _confirmDelete = DateTime.MinValue;
                                string n = _lib.Materials[i].DisplayName;
                                _lib.Materials.RemoveAt(i);
                                SaveLibrary();
                                RefreshCombo(0);
                                ApplyMaterial(0);
                                LoadEditor(0);
                                LibInfo("✓ Supprimé : " + n);
                            }
                        }
                        break;
                    case BtnCfgReset:
                        if ((DateTime.Now - _confirmReset).TotalSeconds > 5)
                        {
                            _confirmReset = DateTime.Now;
                            CfgInfo("⚠ Cliquez encore sur « Valeurs d'usine » pour confirmer.");
                        }
                        else { _confirmReset = DateTime.MinValue; ResetConfig(); }
                        break;
                    case BtnHelp:
                        OpenHelp();
                        break;
                    case BtnCfgOpen:
                        {
                            string d = Path.GetDirectoryName(LaserConfig.ConfigPath);
                            Directory.CreateDirectory(d);
                            Process.Start("explorer.exe", "\"" + d + "\"");
                        }
                        break;
                    case BtnOpenFolder:
                        {
                            string f = (_txtFolder.Text ?? "").Trim().Trim('"');
                            if (f.Length > 0 && Directory.Exists(f)) Process.Start("explorer.exe", "\"" + f + "\"");
                            else Info("Dossier introuvable : " + f);
                        }
                        break;
                    case BtnLibOpen:
                        SaveLibrary();
                        Process.Start("notepad.exe", "\"" + _cfg.LibraryPathOrDefault + "\"");
                        Info("Après modification manuelle, rouvrez le panneau pour recharger la bibliothèque.");
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Write("OnButtonPress " + Id + " : " + ex);
                _app.SendMsgToUser2("LaserRD : " + ex.Message, (int)swMessageBoxIcon_e.swMbStop, (int)swMessageBoxBtn_e.swMbOk);
            }
        }

        public void OnOptionCheck(int Id)
        {
            if (!_active) return;   // évènements émis pendant la construction : ignorés
            if (Id == OptOut || Id == OptIn || Id == OptOn) KeepParams();
            if ((Id == LOptOut || Id == LOptIn || Id == LOptOn) && !_suppress) SetDirty(true);
            if (Id >= OptCorTL && Id <= OptCorBR) ScheduleConfigSave();
            if ((Id == OptCut || Id == OptEngrave) && !_suppress)
            {
                CurTrace.Engrave = Id == OptEngrave;
                RefreshTraceCombo();
            }
            if (Id == OptStartCurrent || Id == OptStartOrigin || Id == OptStartMachine) { UpdateStartHint(); ScheduleConfigSave(); }
            UpdateEnables();
        }

        public void OnComboboxSelectionChanged(int Id, int Item)
        {
            if (!_active) return;
            if (_suppress) return;
            if (Id == CmbMat) { ApplyMaterial(Item); KeepParams(); }
            if (Id == CmbTrace) { int to = Item; Defer(() => SwitchTrace(to)); }
            if (Id == CmbLib)
            {
                bool lost = _libDirty;
                LoadEditor(Item);
                if (lost) LibInfo("Modifications précédentes non enregistrées : abandonnées.");
            }
            if (Id == CmbCtl) ScheduleConfigSave();
        }

        public bool OnSubmitSelection(int Id, object Selection, int SelType, ref string ItemText) => true;

        public void OnClose(int Reason)
        {
            // NE RIEN LIRE dans le panneau ni dans SolidWorks ici : pendant la fermeture, les contrôles sont en
            // cours de destruction (lire un bouton d'option faisait planter SolidWorks). Les tracés sont déjà
            // à jour : ils sont mémorisés au fil des modifications.
            _active = false;
            _ready = false;
        }
        public void AfterClose()
        {
            _active = false;
            _page = null;
            try { _anchorGrid?.Dispose(); } catch { }
            _anchorGrid = null;
            try { _cfgTimer?.Stop(); _cfgTimer?.Dispose(); } catch { }
            _cfgTimer = null;
            foreach (var c in _hosted) { try { c.Dispose(); } catch { } }
            _hosted.Clear();
            _hostTab.Clear();
        }

        // Événements non utilisés (obligatoires pour l'interface)
        public void AfterActivation()
        {
            _active = true;
            Log.Write("Panneau : affiché");
            try { UpdateEnables(); } catch (Exception ex) { Log.Write("UpdateEnables : " + ex); }
            Defer(RestoreSelections);
            ButtonBar.OnError = ex => Log.Write("Bouton : " + ex);
            Defer(() => { _treeFolder?.ShowPath(_cfg.SaveFolder); _treeLib?.ShowPath(_cfg.LibraryPathOrDefault); SetDirty(false); });
        }
        public bool OnHelp() => true;
        public bool OnPreviousPage() => true;
        public bool OnNextPage() => true;
        public bool OnPreview() => true;
        public void OnWhatsNew() { }
        public void OnUndo() { }
        public void OnRedo() { }
        public bool OnTabClicked(int Id)
        {
            // Les fenêtres Windows Forms hébergées ne suivent pas toujours le changement d'onglet de SolidWorks :
            // celles de l'onglet quitté peuvent rester au premier plan et masquer le contenu du nouvel onglet,
            // ou ne pas se redessiner. On les montre / masque nous-mêmes, juste après le changement.
            int tab = Id;
            _curTab = tab;
            Log.Write("Onglet " + tab);
            Defer(() => ShowTabHosts(tab));
            SafeCollect();
            return true;
        }

        private void ShowTabHosts(int tab)
        {
            if (tab != _curTab) return;   // un autre onglet a été cliqué entre-temps
            foreach (var kv in _hostTab)
            {
                try
                {
                    if (kv.Key.IsDisposed) continue;
                    bool show = kv.Value == tab;
                    if (kv.Key.Visible != show) kv.Key.Visible = show;
                    if (show) { kv.Key.Invalidate(true); kv.Key.Update(); }
                }
                catch (Exception ex) { Log.Write("ShowTabHosts : " + ex.Message); }
            }
        }
        public void OnGroupExpand(int Id, bool Expanded) { }
        public void OnGroupCheck(int Id, bool Checked) { }
        public void OnCheckboxCheck(int Id, bool Checked)
        {
            if (Id == ChkSvg) _lastSvg = Checked;
            if (Id == ChkEngOutline) _lastOutline = Checked;
            if (Id == ChkEngOutline || Id == ChkHoles) KeepParams();
        }
        public void OnTextboxChanged(int Id, string Text)
        {
            if (!_active || _suppress) return;
            if (Id == TxtName) SetDirty(true);
            if (Id == TxtCfgFolder || Id == TxtCfgLib) { UpdatePathHints(); ScheduleConfigSave(); }
        }
        public void OnNumberboxChanged(int Id, double Value)
        {
            if (Id < GrpLib) KeepParams();   // champs de l'onglet Travail
            else if (Id == NumBedW || Id == NumBedH) ScheduleConfigSave();
            else if (_active && !_suppress && (Id == NumThick || (Id >= LNumSpeed && Id <= LNumEngPasses))) SetDirty(true);
        }
        public void OnComboboxEditChanged(int Id, string Text) { }
        public void OnListboxSelectionChanged(int Id, int Item) { }
        public void OnSelectionboxFocusChanged(int Id) { }
        public void OnSelectionboxListChanged(int Id, int Count)
        {
            // AUCUN appel à SolidWorks ici : lire la sélection pendant que l'utilisateur clique des arêtes
            // faisait planter SolidWorks (GetSelectedObjectMark / GetPersistReference3). On note seulement
            // que la sélection a changé ; elle est mémorisée plus tard, à un moment calme (voir SafeCollect).
            if (!_active || !_ready || _suppress) return;
            if (Id == SelTrace || Id == SelFace) _selDirty = true;
        }

        /// <summary>
        /// Mémorise les entités du tracé courant et la face de projection, quand l'utilisateur a quitté
        /// la sélection (clic sur un autre contrôle, changement d'onglet). Jamais pendant une sélection.
        /// </summary>
        private void SafeCollect()
        {
            if (!_selDirty || !_active || !_ready || _st == null) return;
            _selDirty = false;
            Defer(() =>
            {
                if (!_ready) return;
                CurTrace.Refs = CollectRefs(MarkTrace);
                _st.ProjRef = CollectRefs(MarkFace).FirstOrDefault() ?? _st.ProjRef;
            });
        }
        public void OnSelectionboxCalloutCreated(int Id) { }
        public void OnSelectionboxCalloutDestroyed(int Id) { }
        public int OnActiveXControlCreated(int Id, bool Status) => -1;
        public void OnSliderPositionChanged(int Id, double Value) { }
        public void OnSliderTrackingCompleted(int Id, double Value) { }
        public bool OnKeystroke(int Wparam, int Message, int Lparam, int Id) => false;
        public void OnPopupMenuItem(int Id) { }
        public void OnPopupMenuItemUpdate(int Id, ref int retval) { }
        public void OnGainedFocus(int Id)
        {
            // L'utilisateur passe à un autre champ : la sélection en cours est terminée
            if (Id != SelTrace && Id != SelFace) SafeCollect();
        }
        public void OnLostFocus(int Id) { }
        public int OnWindowFromHandleControlCreated(int Id, bool Status) => 0;
        public void OnListboxRMBUp(int Id, int PosX, int PosY) { }
        public void OnNumberBoxTrackingCompleted(int Id, double Value) { }
    }
}
