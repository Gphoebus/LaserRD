// ============================================================================
//  LaserRD - Bibliothèque de matériaux (conditions de coupe + kerf)
//  Stockée en JSON dans %APPDATA%\LaserRD\materials.json (modifiable à la main).
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace LaserRD.Core
{
    [DataContract]
    public class Material
    {
        [DataMember(Order = 1)] public string Name { get; set; } = "Nouveau";
        /// <summary>Épaisseur en mm.</summary>
        [DataMember(Order = 2)] public double Thickness { get; set; } = 3;
        /// <summary>Vitesse en mm/s (unité utilisée par les contrôleurs Ruida et RDWorks).</summary>
        [DataMember(Order = 3)] public double Speed { get; set; } = 20;
        /// <summary>Puissance max en %.</summary>
        [DataMember(Order = 4)] public double Power { get; set; } = 100;
        /// <summary>Puissance min en % (angles). Si 0 : égale à Power.</summary>
        [DataMember(Order = 5)] public double MinPower { get; set; } = 0;
        /// <summary>Largeur de trait (kerf) en mm. Le décalage appliqué est Kerf/2.</summary>
        [DataMember(Order = 6)] public double Kerf { get; set; } = 0.135;
        /// <summary>"out", "in" ou "on".</summary>
        [DataMember(Order = 7)] public string KerfSide { get; set; } = "out";
        /// <summary>Gravure (marquage vectoriel) : vitesse en mm/s. 0 = valeur par défaut (100).</summary>
        [DataMember(Order = 8)] public double EngraveSpeed { get; set; } = 100;
        /// <summary>Gravure : puissance en %. 0 = valeur par défaut (15).</summary>
        [DataMember(Order = 9)] public double EngravePower { get; set; } = 15;

        /// <summary>Gravure de surface : pas entre deux lignes de hachure (mm). 0 = 0,1 mm.</summary>
        [DataMember(Order = 10)] public double EngraveStep { get; set; } = 0.1;
        /// <summary>Nombre de passes de découpe. 0 = 1.</summary>
        [DataMember(Order = 11)] public int CutPasses { get; set; } = 1;

        /// <summary>Nombre de passes de gravure. 0 = 1.</summary>
        [DataMember(Order = 12)] public int EngravePasses { get; set; } = 1;
        public int EngravePassesOrDefault => EngravePasses > 0 ? EngravePasses : 1;
        public double EngraveStepOrDefault => EngraveStep > 0 ? EngraveStep : 0.1;
        public int CutPassesOrDefault => CutPasses > 0 ? CutPasses : 1;
        public double EngraveSpeedOrDefault => EngraveSpeed > 0 ? EngraveSpeed : 100;
        public double EngravePowerOrDefault => EngravePower > 0 ? EngravePower : 15;

        public string DisplayName => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0} ep {1} mm - V{2} P{3}% K{4} {5} x{8} / grav. V{6} P{7}% pas {9}", Name, Thickness, Speed, Power, Kerf, KerfSide, EngraveSpeedOrDefault, EngravePowerOrDefault, CutPassesOrDefault, EngraveStepOrDefault);

        public KerfSide Side
        {
            get
            {
                switch ((KerfSide ?? "on").Trim().ToLowerInvariant())
                {
                    case "out": return Core.KerfSide.Out;
                    case "in": return Core.KerfSide.In;
                    default: return Core.KerfSide.On;
                }
            }
        }

        public Material Clone() => (Material)MemberwiseClone();

        public static string SideToString(KerfSide s) => s == Core.KerfSide.Out ? "out" : s == Core.KerfSide.In ? "in" : "on";
    }

    [DataContract]
    public class MaterialLibrary
    {
        [DataMember(Order = 1)] public string Comment { get; set; } =
            "Bibliotheque LaserRD - vitesses en mm/s, puissances en %, kerf = largeur du trait en mm, sens : out / in / on ; EngraveSpeed/EngravePower = gravure vectorielle";
        [DataMember(Order = 2)] public List<Material> Materials { get; set; } = new List<Material>();

        public static string DefaultPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LaserRD", "materials.json");

        public static MaterialLibrary CreateDefault() => new MaterialLibrary
        {
            Materials = new List<Material>
            {
                new Material { Name = "PMMA",   Thickness = 3, Speed = 20, Power = 100, Kerf = 0.135, KerfSide = "out", EngraveSpeed = 200, EngravePower = 15 },
                new Material { Name = "Medium", Thickness = 4, Speed = 15, Power = 90,  Kerf = 0.135, KerfSide = "in",  EngraveSpeed = 150, EngravePower = 20 },
            }
        };

        public static MaterialLibrary Load(string path = null)
        {
            path = path ?? DefaultPath;
            if (!File.Exists(path))
            {
                // Première utilisation : on part du materials.json livré à côté de la DLL (si présent),
                // ce qui permet à l'enseignant de distribuer sa bibliothèque à tous les postes.
                string template = Path.Combine(Path.GetDirectoryName(typeof(MaterialLibrary).Assembly.Location) ?? "", "materials.json");
                if (File.Exists(template) && !string.Equals(Path.GetFullPath(template), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                    File.Copy(template, path);
                    return Load(path);
                }
                var lib = CreateDefault();
                lib.Save(path);
                return lib;
            }
            using (var fs = File.OpenRead(path))
            {
                var ser = new DataContractJsonSerializer(typeof(MaterialLibrary));
                var lib = (MaterialLibrary)ser.ReadObject(fs);
                if (lib.Materials == null) lib.Materials = new List<Material>();
                return lib;
            }
        }

        public void Save(string path = null)
        {
            path = Path.GetFullPath(path ?? DefaultPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var ms = new MemoryStream())
            {
                using (var w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true, "  "))
                {
                    new DataContractJsonSerializer(typeof(MaterialLibrary)).WriteObject(w, this);
                }
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        /// <summary>Ajoute ou remplace (même nom + même épaisseur).</summary>
        public void Upsert(Material m)
        {
            Materials.RemoveAll(x => string.Equals(x.Name, m.Name, StringComparison.OrdinalIgnoreCase)
                                     && Math.Abs(x.Thickness - m.Thickness) < 1e-6);
            Materials.Add(m);
            Materials = Materials.OrderBy(x => x.Name).ThenBy(x => x.Thickness).ToList();
        }
    }
}
