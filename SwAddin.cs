// ============================================================================
//  LaserRD - Complément SolidWorks 2025 : export de découpe laser Ruida (.rd)
//  Point d'entrée du complément (ISwAddin) + enregistrement COM.
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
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
        private LaserPage _page;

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
            Log.Write("ConnectToSW : terminé");
            return true;
        }

        public bool DisconnectFromSW()
        {
            RemoveCommands();
            _page = null;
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
        public void OpenLaserPanel()
        {
            try
            {
                _page = new LaserPage(this);
                _page.Show();
            }
            catch (Exception ex)
            {
                _swApp.SendMsgToUser2("LaserRD : " + ex.Message,
                    (int)swMessageBoxIcon_e.swMbStop, (int)swMessageBoxBtn_e.swMbOk);
            }
        }

        /// <summary>1 = commande active (pièce ouverte), 0 = grisée.</summary>
        public int EnableLaserPanel()
        {
            // Appelé très souvent par SolidWorks (à chaque rafraîchissement des menus) : le minimum d'appels
            try
            {
                var doc = _swApp?.ActiveDoc as IModelDoc2;
                return (doc != null && doc.GetType() == (int)swDocumentTypes_e.swDocPART) ? 1 : 0;
            }
            catch { return 0; }
        }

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
