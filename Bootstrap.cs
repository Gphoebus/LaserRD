// ============================================================================
//  LaserRD - Démarrage robuste : journal + résolution des DLL SolidWorks
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace System.Runtime.CompilerServices
{
    // Attribut nécessaire au "module initializer" (C# 9) sous .NET Framework 4.8
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    internal sealed class ModuleInitializerAttribute : Attribute { }
}

namespace LaserRD
{
    /// <summary>Journal texte dans %APPDATA%\LaserRD\log.txt</summary>
    internal static class Log
    {
        public static string FilePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LaserRD", "log.txt");

        public static void Write(string msg)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
            }
            catch { /* le journal ne doit jamais faire planter le complément */ }
        }
    }

    /// <summary>Version du complément et chemin de l'aide (affichés par l'onglet Laser RD).</summary>
    internal static class AppInfo
    {
        /// <summary>Version lue dans l'assembly (Properties\AssemblyInfo.cs).</summary>
        public static string VersionText => typeof(AppInfo).Assembly.GetName().Version?.ToString() ?? "?";

        /// <summary>Aide HTML : Aide\ à côté de la DLL, sinon le dossier des sources (bin\Release\..\..\Aide).</summary>
        public static string HelpPath
        {
            get
            {
                string dir = Path.GetDirectoryName(typeof(AppInfo).Assembly.Location) ?? "";
                string p = Path.Combine(dir, "Aide", "LaserRD_aide.html");
                if (File.Exists(p)) return p;
                string src = Path.GetFullPath(Path.Combine(dir, "..", "..", "Aide", "LaserRD_aide.html"));
                return File.Exists(src) ? src : p;
            }
        }
    }

    internal static class Bootstrap
    {
        /// <summary>
        /// Exécuté au chargement de LaserRD.dll, AVANT toute utilisation des types SolidWorks.
        /// Si la version des DLL d'interop compilée (ex. 2020) diffère de celle de SolidWorks (ex. 2025),
        /// on redirige vers les DLL déjà chargées par SolidWorks, sinon vers celles du dossier du complément.
        /// </summary>
        [System.Runtime.CompilerServices.ModuleInitializer]
        internal static void Init()
        {
            try
            {
                Log.Write("---- Chargement de LaserRD.dll depuis " + typeof(Bootstrap).Assembly.Location +
                          " (.NET " + Environment.Version + ", " + (Environment.Is64BitProcess ? "x64" : "x86") + ")");
                AppDomain.CurrentDomain.AssemblyResolve += OnResolve;
            }
            catch (Exception ex) { Log.Write("Bootstrap : " + ex); }
        }

        private static Assembly OnResolve(object sender, ResolveEventArgs args)
        {
            try
            {
                var name = new AssemblyName(args.Name);
                if (!name.Name.StartsWith("SolidWorks.Interop.", StringComparison.OrdinalIgnoreCase)) return null;
                var loaded = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => string.Equals(a.GetName().Name, name.Name, StringComparison.OrdinalIgnoreCase));
                if (loaded != null)
                {
                    Log.Write("Redirection " + args.Name + " -> " + loaded.FullName);
                    return loaded;
                }
                string local = Path.Combine(Path.GetDirectoryName(typeof(Bootstrap).Assembly.Location), name.Name + ".dll");
                if (File.Exists(local))
                {
                    Log.Write("Chargement local " + local);
                    return Assembly.LoadFrom(local);
                }
                Log.Write("Introuvable : " + args.Name);
            }
            catch (Exception ex) { Log.Write("AssemblyResolve : " + ex); }
            return null;
        }
    }
}
