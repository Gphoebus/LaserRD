// ============================================================================
//  LaserRD - Complément SolidWorks 2025 : export de découpe laser Ruida (.rd)
//  Point d'entrée du complément (ISwAddin) + enregistrement COM.
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SolidWorks.Interop.swpublished;

namespace LaserRD
{
    [Guid("bbe53250-7297-49fd-9ec5-8bf05f941063")]
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDispatch)] // IDispatch obligatoire : SolidWorks appelle les callbacks par leur nom
    public class SwAddin : ISwAddin
    {
        public const string AddinTitle = "LaserRD - Export découpe laser Ruida";
        public const string AddinDescription = "Génère un fichier .rd (RDWorks / contrôleur Ruida) à partir d'une face et d'arêtes - Phoebus du F.L.A.L.";

        private ISldWorks _swApp;
        private ICommandManager _cmdMgr;
        private int _cookie;
        private const int MainCmdGroupId = 7401;
        private const int CmdOpenPanelId = 0;

        public ISldWorks SwApp => _swApp;

        // --------------------------------------------------------------------
        //  Connexion / déconnexion
        // --------------------------------------------------------------------
        public SwAddin()
        {
            Log.Write("SwAddin : objet créé par SolidWorks");
        }

        public bool ConnectToSW(object ThisSW, int Cookie)
        {
            Log.Write("ConnectToSW : début");
            try
            {
                _swApp = (ISldWorks)ThisSW;
                _cookie = Cookie;
                Log.Write("SolidWorks version " + _swApp.RevisionNumber());
                _swApp.SetAddinCallbackInfo2(0, this, _cookie);
                _cmdMgr = _swApp.GetCommandManager(_cookie);
            }
            catch (Exception ex)
            {
                Log.Write("ConnectToSW ERREUR : " + ex);
                System.Windows.Forms.MessageBox.Show("LaserRD n'a pas pu démarrer :\n" + ex.Message +
                    "\n\nDétails : " + Log.FilePath, "LaserRD");
                return false;
            }
            try
            {
                AddCommands();
            }
            catch (Exception ex)
            {
                // Le complément reste chargé : la commande reste accessible même si la barre d'outils a échoué
                Log.Write("AddCommands ERREUR : " + ex);
                System.Windows.Forms.MessageBox.Show("LaserRD : la barre d'outils n'a pas pu être créée :\n" + ex.Message +
                    "\n\nDétails : " + Log.FilePath, "LaserRD");
            }
            try { StartDocPanes(); }
            catch (Exception ex) { Log.Write("Volet de gauche ERREUR : " + ex); }
            Log.Write("ConnectToSW : terminé");
            return true;
        }

        public bool DisconnectFromSW()
        {
            DeleteDocPanes();
            RemoveCommands();
            Marshal.ReleaseComObject(_cmdMgr);
            _cmdMgr = null;
            Marshal.ReleaseComObject(_swApp);
            _swApp = null;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return true;
        }

        // --------------------------------------------------------------------
        //  Commandes (menu Outils + barre d'outils + onglet CommandManager)
        // --------------------------------------------------------------------
        private void AddCommands()
        {
            int err = 0;
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string[] icons =
            {
                Path.Combine(dir, "Icons", "icon_20.png"), Path.Combine(dir, "Icons", "icon_32.png"),
                Path.Combine(dir, "Icons", "icon_40.png"), Path.Combine(dir, "Icons", "icon_64.png"),
                Path.Combine(dir, "Icons", "icon_96.png"), Path.Combine(dir, "Icons", "icon_128.png")
            };

            // Supprime un éventuel groupe d'une version précédente (ignorePrevious = true)
            foreach (var ic in icons) if (!File.Exists(ic)) Log.Write("Icône manquante : " + ic);
            ICommandGroup grp = _cmdMgr.CreateCommandGroup2(MainCmdGroupId, "Laser RD",
                "Export découpe laser Ruida", "Export .rd pour découpe laser", -1, true, ref err);
            if (grp == null) throw new InvalidOperationException("CreateCommandGroup2 a échoué (code " + err + ")");
            grp.IconList = icons;
            grp.MainIconList = icons;

            int idx = grp.AddCommandItem2("Export découpe laser (.rd)", -1,
                "Ouvrir le panneau d'export de découpe laser", "Export laser .rd", 0,
                nameof(OpenLaserPanel), nameof(EnableLaserPanel), CmdOpenPanelId,
                (int)(swCommandItemType_e.swMenuItem | swCommandItemType_e.swToolbarItem));
            grp.HasToolbar = true;
            grp.HasMenu = true;
            try { grp.ShowInDocumentType = (int)swDocTemplateTypes_e.swDocTemplateTypePART; }
            catch (Exception ex) { Log.Write("ShowInDocumentType : " + ex.Message); }
            grp.Activate();

            // Onglet "Laser RD" dans le CommandManager des pièces
            Log.Write("Groupe de commandes créé (code " + err + ")");
            try
            {
                int docType = (int)swDocumentTypes_e.swDocPART;
                ICommandTab tab = _cmdMgr.GetCommandTab(docType, "Laser RD");
                if (tab != null) _cmdMgr.RemoveCommandTab((CommandTab)tab);
                tab = _cmdMgr.AddCommandTab(docType, "Laser RD");
                if (tab == null) { Log.Write("Onglet non créé (AddCommandTab a renvoyé null)"); return; }
                ICommandTabBox box = tab.AddCommandTabBox();
                int[] ids = { grp.get_CommandID(idx) };
                int[] txt = { (int)swCommandTabButtonTextDisplay_e.swCommandTabButton_TextBelow };
                box.AddCommands(ids, txt);
                Log.Write("Onglet 'Laser RD' créé");
            }
            catch (Exception ex)
            {
                Log.Write("Onglet ERREUR (non bloquant) : " + ex);
            }
        }

        private void RemoveCommands()
        {
            try
            {
                ICommandTab tab = _cmdMgr.GetCommandTab((int)swDocumentTypes_e.swDocPART, "Laser RD");
                if (tab != null) _cmdMgr.RemoveCommandTab((CommandTab)tab);
                _cmdMgr.RemoveCommandGroup(MainCmdGroupId);
            }
            catch { /* SolidWorks se ferme : rien à faire */ }
        }

        // Callbacks appelés par SolidWorks (par leur nom) : doivent rester publics.
        /// <summary>Bouton « Export découpe laser » : affiche l'onglet Laser RD du volet de gauche de la pièce.</summary>
        public void OpenLaserPanel()
        {
            try
            {
                var doc = _swApp.ActiveDoc as IModelDoc2;   // clic de l'utilisateur : moment calme
                if (doc == null || doc.GetType() != (int)swDocumentTypes_e.swDocPART)
                {
                    _swApp.SendMsgToUser2("LaserRD : ouvrez une pièce (.sldprt) avant d'ouvrir l'onglet de découpe laser.",
                        (int)swMessageBoxIcon_e.swMbInformation, (int)swMessageBoxBtn_e.swMbOk);
                    return;
                }
                var dp = FindPane(doc) ?? CreateDocPane(doc);
                if (dp == null)
                {
                    _swApp.SendMsgToUser2("LaserRD : l'onglet Laser RD n'a pas pu être créé. Détails : " + Log.FilePath,
                        (int)swMessageBoxIcon_e.swMbStop, (int)swMessageBoxBtn_e.swMbOk);
                    return;
                }
                dp.View.ActivateView();
                if (dp.Pane == null)
                    try { dp.Pane = dp.View.GetControl() as LaserPane; } catch { }
                dp.Pane?.DocChanged();
            }
            catch (Exception ex)
            {
                Log.Write("OpenLaserPanel : " + ex);
                _swApp.SendMsgToUser2("LaserRD : " + ex.Message, (int)swMessageBoxIcon_e.swMbStop, (int)swMessageBoxBtn_e.swMbOk);
            }
        }

        // --------------------------------------------------------------------
        //  Volet de gauche (à côté de FeatureManager, PropertyManager...) :
        //  un onglet « Laser RD » avec son icône, créé pour CHAQUE pièce ouverte.
        //  Règle anti-plantage : les notifications SolidWorks ne font que relancer
        //  une minuterie ; la création des onglets se fait dans la minuterie.
        // --------------------------------------------------------------------
        private sealed class DocPane
        {
            public IModelDoc2 Doc;
            public FeatMgrView View;
            public LaserPane Pane;
            public PartDoc Part;
            public DPartDocEvents_DestroyNotify2EventHandler OnDestroy;
        }

        private readonly List<DocPane> _docPanes = new List<DocPane>();
        private System.Windows.Forms.Timer _paneTimer;
        private const string PaneTip = "Laser RD : découpe et gravure laser (.rd)";

        private void StartDocPanes()
        {
            LaserPane.App = _swApp;
            try { PaneKeyboard.Install(); } catch (Exception ex) { Log.Write("Clavier de l'onglet : " + ex.Message); }
            _paneTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _paneTimer.Tick += (s, e) =>
            {
                _paneTimer.Stop();
                try { SyncDocPanes(); }
                catch (Exception ex) { Log.Write("Volet de gauche : " + ex); }
            };
            var sw = _swApp as SldWorks;
            if (sw != null)
            {
                sw.ActiveModelDocChangeNotify += OnActiveDocChange;
                sw.FileNewNotify2 += OnFileNew;
                sw.FileOpenPostNotify += OnFileOpenPost;
            }
            _paneTimer.Start();     // pièces déjà ouvertes au chargement du complément
        }

        // Évènements SolidWorks : on ne fait RIEN d'autre que relancer la minuterie
        private void Poke() { if (_paneTimer != null) { _paneTimer.Stop(); _paneTimer.Start(); } }
        private int OnActiveDocChange() { Poke(); return 0; }
        private int OnFileNew(object newDoc, int docType, string templateName) { Poke(); return 0; }
        private int OnFileOpenPost(string fileName) { Poke(); return 0; }

        private DocPane FindPane(IModelDoc2 doc)
        {
            foreach (var dp in _docPanes) if (ReferenceEquals(dp.Doc, doc)) return dp;
            return null;
        }

        /// <summary>Appelé par la minuterie : onglet Laser RD pour la pièce active (créé si besoin), puis relecture.</summary>
        private void SyncDocPanes()
        {
            var doc = _swApp.ActiveDoc as IModelDoc2;
            if (doc == null || doc.GetType() != (int)swDocumentTypes_e.swDocPART) return;
            var dp = FindPane(doc) ?? CreateDocPane(doc);
            if (dp == null) return;
            if (dp.Pane == null)
                try { dp.Pane = dp.View.GetControl() as LaserPane; } catch { }
            dp.Pane?.DocChanged();
        }

        /// <summary>Icône au format BMP (18 x 18) pour les fonctions qui n'acceptent qu'un fichier bitmap.</summary>
        private static bool _bmpDone;
        private static string TabBitmap(string dir)
        {
            string bmp = Path.Combine(Path.GetDirectoryName(Log.FilePath), "onglet_laserrd.bmp");
            try
            {
                if (!_bmpDone)
                {
                    _bmpDone = true;
                    using (var src = System.Drawing.Image.FromFile(Path.Combine(dir, "Icons", "icon_20.png")))
                    using (var b = new System.Drawing.Bitmap(18, 18, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(b))
                        {
                            g.Clear(System.Drawing.Color.White);
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(src, 0, 0, 18, 18);
                        }
                        b.Save(bmp, System.Drawing.Imaging.ImageFormat.Bmp);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Volet de gauche : icône BMP : " + ex.Message); }
            return bmp;
        }

        private DocPane CreateDocPane(IModelDoc2 doc)
        {
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string[] icons =
            {
                Path.Combine(dir, "Icons", "icon_20.png"), Path.Combine(dir, "Icons", "icon_32.png"),
                Path.Combine(dir, "Icons", "icon_40.png"), Path.Combine(dir, "Icons", "icon_64.png"),
                Path.Combine(dir, "Icons", "icon_96.png"), Path.Combine(dir, "Icons", "icon_128.png")
            };
            string title = "";
            try { title = doc.GetTitle(); } catch { }
            var mvm = doc.ModelViewManager;
            if (mvm == null) { Log.Write("Volet de gauche : ModelViewManager indisponible (" + title + ")"); return null; }
            var dp = new DocPane { Doc = doc };
            // swFeatMgrPaneBottom = le volet principal (celui de l'arbre quand le volet N'est PAS partagé).
            // swFeatMgrPaneTop n'est visible que si l'utilisateur partage le volet en deux : c'est là que
            // la 1.0.0.5 créait l'onglet, d'où un onglet invisible.
            int pane = (int)swFeatMgrPane_e.swFeatMgrPaneBottom;

            // 1.0.0.7 : l'onglet affiche une fenêtre Windows Forms ordinaire (par son handle), comme les autres
            // fenêtres hébergées qui s'affichent bien dans SolidWorks. Le contrôle ActiveX (1.0.0.6) apparaissait
            // vide : seuls les cadres et ascenseurs étaient dessinés. Le clavier passe par PaneKeyboard.
            try
            {
                dp.Pane = new LaserPane();
                dp.Pane.CreateControl();
                dp.View = mvm.CreateFeatureMgrWindowFromHandlex64(TabBitmap(dir), dp.Pane.Handle.ToInt64(), PaneTip, pane) as FeatMgrView;
                Log.Write("Volet de gauche : CreateFeatureMgrWindowFromHandlex64 -> " + (dp.View == null ? "null" : "onglet créé"));
            }
            catch (Exception ex) { Log.Write("Volet de gauche : CreateFeatureMgrWindowFromHandlex64 : " + ex.Message); }
            if (dp.View == null)
            {
                // Repli : contrôle ActiveX créé par SolidWorks (méthode de la 1.0.0.6)
                try { dp.Pane?.Dispose(); } catch { }
                dp.Pane = null;
                try
                {
                    dp.View = mvm.CreateFeatureMgrControl3(TabBitmap(dir), LaserPane.ProgIdName, "", PaneTip, pane) as FeatMgrView;
                    Log.Write("Volet de gauche : CreateFeatureMgrControl3 -> " + (dp.View == null ? "null" : "onglet créé"));
                    if (dp.View != null) dp.Pane = dp.View.GetControl() as LaserPane;
                }
                catch (Exception ex) { Log.Write("Volet de gauche : CreateFeatureMgrControl3 : " + ex.Message); }
                if (dp.View == null) { Log.Write("Volet de gauche : création impossible (" + title + ")"); return null; }
            }
            dp.Pane?.Init(_swApp);
            dp.Part = doc as PartDoc;
            if (dp.Part != null)
            {
                dp.OnDestroy = t => { _docPanes.Remove(dp); return 0; };   // aucun appel SolidWorks ici
                dp.Part.DestroyNotify2 += dp.OnDestroy;
            }
            _docPanes.Add(dp);
            long hwnd = 0;
            try { hwnd = dp.View.GetFeatMgrViewWndx64(); } catch { }
            Log.Write("Volet de gauche : onglet Laser RD créé pour " + title + " (fenêtre " + hwnd + ", volet "
                + (pane == (int)swFeatMgrPane_e.swFeatMgrPaneBottom ? "principal" : "haut") + ")");
            LogTabs(mvm);
            return dp;
        }

        /// <summary>Journal : liste des onglets du volet de gauche, pour vérifier que Laser RD y figure.</summary>
        private static void LogTabs(IModelViewManager mvm)
        {
            try
            {
                var tabs = mvm.GetFeatureManagerTabs() as string[];
                Log.Write("Volet de gauche : " + (tabs?.Length ?? 0) + " onglet(s) : "
                    + (tabs == null ? "?" : string.Join(" | ", tabs)) + " ; onglet actif n° " + mvm.ActiveFeatureManagerTabIndex);
            }
            catch (Exception ex) { Log.Write("Volet de gauche : lecture des onglets : " + ex.Message); }
        }

        private void DeleteDocPanes()
        {
            try
            {
                _paneTimer?.Stop();
                var sw = _swApp as SldWorks;
                if (sw != null)
                {
                    sw.ActiveModelDocChangeNotify -= OnActiveDocChange;
                    sw.FileNewNotify2 -= OnFileNew;
                    sw.FileOpenPostNotify -= OnFileOpenPost;
                }
            }
            catch (Exception ex) { Log.Write("Volet de gauche : évènements : " + ex.Message); }
            foreach (var dp in _docPanes.ToArray())
            {
                try
                {
                    if (dp.Part != null && dp.OnDestroy != null) dp.Part.DestroyNotify2 -= dp.OnDestroy;
                    dp.View?.DeleteView();
                }
                catch (Exception ex) { Log.Write("Volet de gauche : suppression : " + ex.Message); }
            }
            _docPanes.Clear();
            _paneTimer?.Dispose();
            _paneTimer = null;
            LaserPane.App = null;
            try { PaneKeyboard.Uninstall(); } catch { }
        }

        /// <summary>
        /// Toujours 1, SANS aucun appel à SolidWorks. Ce rappel est appelé en permanence, y compris pendant
        /// l'ouverture d'un fichier ou la création d'une vue : lire ActiveDoc / GetType à ce moment-là
        /// faisait planter SolidWorks (journaux FileOpenPreNotify / ViewNewNotify, puis get_ActiveDoc / GetType).
        /// La commande n'est affichée que dans les pièces (ShowInDocumentType) et OpenLaserPanel vérifie le document.
        /// </summary>
        public int EnableLaserPanel() => 1;

        // --------------------------------------------------------------------
        //  Enregistrement COM (RegAsm /codebase) : clés lues par SolidWorks
        // --------------------------------------------------------------------
        [ComRegisterFunction]
        public static void RegisterFunction(Type t)
        {
            string key = "SOFTWARE\\SolidWorks\\Addins\\{" + t.GUID.ToString() + "}";
            using (RegistryKey rk = Registry.LocalMachine.CreateSubKey(key))
            {
                rk.SetValue(null, 1);                      // 1 = coché dans Outils > Compléments
                rk.SetValue("Title", AddinTitle);
                rk.SetValue("Description", AddinDescription);
            }
            // Chargement au démarrage de SolidWorks
            string startup = "Software\\SolidWorks\\AddInsStartup\\{" + t.GUID.ToString() + "}";
            using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(startup))
            {
                rk.SetValue(null, 1, RegistryValueKind.DWord);
            }
        }

        [ComUnregisterFunction]
        public static void UnregisterFunction(Type t)
        {
            try
            {
                Registry.LocalMachine.DeleteSubKey("SOFTWARE\\SolidWorks\\Addins\\{" + t.GUID + "}", false);
                Registry.CurrentUser.DeleteSubKey("Software\\SolidWorks\\AddInsStartup\\{" + t.GUID + "}", false);
            }
            catch { }
        }
    }
}
