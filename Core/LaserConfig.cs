// ============================================================================
//  LaserRD - Configuration (onglet "Configuration" du panneau)
//  Stockée en JSON dans %APPDATA%\LaserRD\config.json (modifiable à la main).
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace LaserRD.Core
{
    /// <summary>Coin où se trouve le zéro (origine) de la machine, vu de face.</summary>

    /// <summary>Contrôleurs pris en charge.</summary>
    public static class Controllers
    {
        /// <summary>Noms affichés. Tous les RDC644x/654x utilisent la clé de brouillage 0x88.</summary>
        public static readonly string[] Names = { "RDC6442G", "RDC6442S / RDC6445G (même format)" };
        public static byte Magic(string name) => 0x88;
    }

    [DataContract]
    public class LaserConfig
    {
        /// <summary>Contrôleur de la machine (détermine le codage du .rd).</summary>
        [DataMember(Order = 1)] public string Controller { get; set; } = "RDC6442G";
        /// <summary>Dossier d'enregistrement par défaut des .rd. Vide = dossier de la pièce.</summary>
        [DataMember(Order = 2)] public string SaveFolder { get; set; } = "";
        /// <summary>Chemin du fichier bibliothèque. Vide = %APPDATA%\LaserRD\materials.json.</summary>
        [DataMember(Order = 3)] public string LibraryPath { get; set; } = "";
        /// <summary>Origine pièce (grille 3x3) proposée à l'ouverture. Par défaut en haut à gauche : avec la tête
        /// au zéro machine (en haut à gauche), la pièce part vers la droite et vers l'avant, donc dans la machine.</summary>
        [DataMember(Order = 5)] public int DefaultAnchor { get; set; } = (int)Anchor.TopLeft;
        /// <summary>Zone de travail de la machine en mm (0 = non vérifiée). Par défaut 500 x 300 mm.</summary>
        public const double DefaultBedWidth = 500, DefaultBedHeight = 300;
        [DataMember(Order = 6)] public double BedWidth { get; set; } = DefaultBedWidth;
        [DataMember(Order = 7)] public double BedHeight { get; set; } = DefaultBedHeight;
        /// <summary>Correction d'orientation : 0 = standard RDWorks, 1 = miroir gauche/droite, 2 = miroir haut/bas, 3 = rotation 180°.</summary>
        [DataMember(Order = 8)] public int Orientation { get; set; } = 0;

        public static readonly string[] OrientationNames =
            { "Standard (comme RDWorks)", "Miroir gauche / droite", "Miroir haut / bas", "Rotation 180°" };
        /// <summary>Démarrage du cycle : 0 = position actuelle, 1 = origine définie, 2 = zéro machine.</summary>
        [DataMember(Order = 9)] public int StartMode { get; set; } = 2;
        /// <summary>Version du format de config.json (2 = zone de travail 500 x 300 par défaut).</summary>
        [DataMember(Order = 10)] public int Version { get; set; } = CurrentVersion;
        public const int CurrentVersion = 3;

        public string OrientationName => OrientationNames[Math.Max(0, Math.Min(3, Orientation))];

        /// <summary>Zéro à droite : X+ vers la gauche, donc miroir X dans le repère machine.</summary>
        // Le .rd est écrit dans le repère de RDWorks / RDCAM : X vers la droite, Y vers le bas, vu de dessus.
        // C'est le contrôleur qui tient compte du coin du zéro machine (réglage constructeur) :
        // il ne faut donc PAS retourner X pour une machine dont le zéro est à droite.
        public bool MirrorX => Orientation == 1 || Orientation == 3;
        /// <summary>Zéro en haut : Y+ vers le bas, donc miroir Y.</summary>
        /// <summary>Y du dessin (vers le haut) -> Y du fichier (vers le bas) : retournement de base, annulé par 2 et 3.</summary>
        public bool MirrorY => !(Orientation == 2 || Orientation == 3);
        public byte Magic => Controllers.Magic(Controller);

        public string LibraryPathOrDefault =>
            string.IsNullOrWhiteSpace(LibraryPath) ? MaterialLibrary.DefaultPath : LibraryPath.Trim().Trim('"');

        public static string ConfigPath =>
            Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "LaserRD", "config.json");

        /// <summary>Dernière erreur de lecture (null si aucune).</summary>
        public static string LoadError;

        public static LaserConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    LaserConfig cfg;
                    using (var fs = File.OpenRead(ConfigPath))
                        cfg = (LaserConfig)new DataContractJsonSerializer(typeof(LaserConfig)).ReadObject(fs) ?? new LaserConfig();
                    // Ancienne config (avant la version 2) : la zone de travail valait 0 x 0 par défaut.
                    // Si elle n'avait jamais été renseignée, on applique la nouvelle valeur par défaut 500 x 300 mm.
                    if (cfg.Version < CurrentVersion)
                    {
                        if (cfg.Version < 2 && cfg.BedWidth <= 0 && cfg.BedHeight <= 0) { cfg.BedWidth = DefaultBedWidth; cfg.BedHeight = DefaultBedHeight; }
                        // Version 3 : le zéro machine est en haut à GAUCHE (et non à droite comme supposé avant).
                        // L'ancienne case par défaut « haut droite » envoyait la pièce à gauche de la tête :
                        // débordement en X avec la tête au zéro. Elle devient « haut gauche ».
                        if (cfg.Version < 3)
                        {
                            if (cfg.DefaultAnchor == (int)Anchor.TopRight) cfg.DefaultAnchor = (int)Anchor.TopLeft;
                        }
                        cfg.Version = CurrentVersion;
                        try { cfg.Save(); } catch { }
                    }
                    return cfg;
                }
            }
            catch (Exception ex) { LoadError = ex.Message; }
            return new LaserConfig();
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
            using (var ms = new MemoryStream())
            {
                using (var w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true, "  "))
                    new DataContractJsonSerializer(typeof(LaserConfig)).WriteObject(w, this);
                File.WriteAllBytes(ConfigPath, ms.ToArray());
            }
        }

        [OnDeserializing]
        private void Defaults(StreamingContext c)
        {
            // DataContract n'exécute pas les initialiseurs : valeurs par défaut pour les clés absentes
            Controller = "RDC6442G"; SaveFolder = ""; LibraryPath = "";
            Orientation = 0; StartMode = 2; DefaultAnchor = (int)Anchor.TopLeft;
            BedWidth = DefaultBedWidth; BedHeight = DefaultBedHeight;
            Version = 0;   // clé absente = ancienne config (migrée au chargement)
        }
    }
}
