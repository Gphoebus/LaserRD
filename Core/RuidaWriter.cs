// ============================================================================
//  LaserRD - Encodeur de fichiers Ruida (.rd, RDWorks / contrôleurs RDC644x)
//
//  Le format .rd est propriétaire et NON documenté par Ruida. Cet encodeur
//  reprend la structure produite par le module Ruida du logiciel libre MeerK40t
//  (meerk40t/ruida/rdjob.py, version 0.9.x, licence MIT), lui-même issu de la
//  rétro-ingénierie communautaire (projet "ruida-laser" d'edhv/jnweiger).
//
//  Certain (vérifié par plusieurs sources) :
//    - brouillage octet par octet ("swizzle") avec la clé magique 0x88 ;
//    - nombres codés sur 7 bits par octet (bit de poids fort toujours à 0) ;
//    - coordonnées en micromètres, vitesses en µm/s, puissance 0..16383 = 0..100 % ;
//    - commandes de déplacement / découpe 0x88, 0x89, 0x8A, 0x8B, 0xA8, 0xA9, 0xAA, 0xAB ;
//    - fin de fichier 0xD7.
//  Moins certain (reproduit tel quel depuis MeerK40t, rôle exact inconnu) :
//    - certaines commandes d'en-tête (E7 0x.., F1 0x.., valeurs de ARRAY_REPEAT) ;
//    - l'orientation des axes : dépend du réglage de la machine (origine en haut à droite
//      sur la plupart des machines chinoises) -> options MirrorX / MirrorY.
//
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LaserRD.Core
{
    /// <summary>Paramètres d'une couche (layer) Ruida.</summary>
    public class RuidaLayer
    {
        /// <summary>Vitesse de découpe en mm/s (unité native Ruida).</summary>
        public double SpeedMmPerS = 20;
        /// <summary>Puissance maximale en % (0..100).</summary>
        public double MaxPowerPercent = 100;
        /// <summary>Puissance minimale en % (utilisée dans les angles / ralentissements).</summary>
        public double MinPowerPercent = 100;
        /// <summary>Couleur de calque affichée sur le contrôleur (0xBBGGRR).</summary>
        public int Color = 0x0000FF; // rouge
        /// <summary>Contours à découper (mm, repère machine).</summary>
        public List<Polyline2D> Paths = new List<Polyline2D>();
    }

    /// <summary>Position de départ du travail (réglage "Start position" de RDWorks).</summary>
    public enum StartMode
    {
        /// <summary>Position actuelle de la tête (commande D8 12).</summary>
        CurrentPosition = 0,
        /// <summary>Origine définie sur le pupitre (commande D8 11, "Origin" / ancre).</summary>
        UserOrigin = 1,
        /// <summary>Zéro machine, coordonnées absolues (commande D8 10).</summary>
        MachineZero = 2
    }

    /// <summary>Point d'ancrage : position de la tête par rapport à la pièce (grille 3x3 de RDWorks).</summary>
    public enum Anchor
    {
        TopLeft = 0, TopCenter = 1, TopRight = 2,
        MiddleLeft = 3, Center = 4, MiddleRight = 5,
        BottomLeft = 6, BottomCenter = 7, BottomRight = 8
    }

    public class RuidaWriter
    {
        public const byte DefaultMagic = 0x88;

        /// <summary>Position de départ écrite dans l'en-tête.</summary>
        public StartMode Start = StartMode.MachineZero;

        private readonly List<byte> _buf = new List<byte>();
        private readonly byte[] _lut = new byte[256];
        private bool _firstMove = true;

        public RuidaWriter(byte magic = DefaultMagic)
        {
            for (int i = 0; i < 256; i++) _lut[i] = Swizzle((byte)i, magic);
        }

        // ------------------------------------------------------------------
        //  Brouillage (identique à swizzle_byte de MeerK40t)
        // ------------------------------------------------------------------
        public static byte Swizzle(byte b, byte magic)
        {
            int x = b;
            x ^= (x >> 7) & 0xFF;
            x ^= (x << 7) & 0xFF;
            x ^= (x >> 7) & 0xFF;   // échange des bits 0 et 7
            x ^= magic;
            x = (x + 1) & 0xFF;
            return (byte)x;
        }

        public static byte Unswizzle(byte b, byte magic)
        {
            int x = (b - 1) & 0xFF;
            x ^= magic;
            x ^= (x >> 7) & 0xFF;
            x ^= (x << 7) & 0xFF;
            x ^= (x >> 7) & 0xFF;
            return (byte)x;
        }

        // ------------------------------------------------------------------
        //  Codage des nombres
        // ------------------------------------------------------------------
        private static byte[] Enc14(long v) => new[] { (byte)((v >> 7) & 0x7F), (byte)(v & 0x7F) };

        private static byte[] Enc35(long v) => new[]
        {
            (byte)((v >> 28) & 0x7F), (byte)((v >> 21) & 0x7F), (byte)((v >> 14) & 0x7F),
            (byte)((v >> 7) & 0x7F), (byte)(v & 0x7F)
        };

        private static byte[] Coord(long um) => Enc35(um);
        private static byte[] RelCoord(long um) => Enc14(um);
        private static byte[] Power(double percent) => Enc14((long)Math.Round(Clamp(percent, 0, 100) * 16383 / 100.0));
        private static byte[] Speed(double mmPerS) => Enc35((long)Math.Round(mmPerS * 1000));
        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        private void Cmd(params object[] parts)
        {
            foreach (var p in parts)
            {
                if (p is byte b) _buf.Add(b);
                else if (p is int i) _buf.Add((byte)i);
                else if (p is byte[] arr) _buf.AddRange(arr);
                else throw new ArgumentException("type inattendu");
            }
        }

        // ------------------------------------------------------------------
        //  Écriture d'un travail complet
        // ------------------------------------------------------------------
        /// <summary>
        /// Construit le fichier .rd (non brouillé) en mémoire.
        /// Les coordonnées des couches doivent être en mm, positives, dans le repère machine.
        /// </summary>
        public byte[] BuildPlain(IList<RuidaLayer> layers)
        {
            _buf.Clear();
            _firstMove = true;
            var all = layers.SelectMany(l => l.Paths).ToList();
            if (all.Count == 0) throw new InvalidOperationException("Aucun contour à écrire.");
            long[] b = BoundsUm(all);
            long minX = b[0], minY = b[1], maxX = b[2], maxY = b[3];

            // --- En-tête (ordre repris de MeerK40t RDJob.write_header) ---
            // REF_POINT : 0x10 = zéro machine (absolu), 0x11 = origine définie, 0x12 = position actuelle
            Cmd(0xD8, Start == StartMode.MachineZero ? 0x10 : Start == StartMode.UserOrigin ? 0x11 : 0x12);
            if (Start == StartMode.MachineZero)
            {
                Cmd(0xE6, 0x01);                   // SET_ABSOLUTE
                Cmd(0xF0);                         // REF_POINT_SET
            }
            // Modes relatifs (position actuelle / origine) : RDCAM n'écrit ni E6 01 ni F0 (fichier de référence du 15/12/2026).
            Cmd(0xF1, 0x02, 0x00);                 // ENABLE_BLOCK_CUTTING = 0
            Cmd(0xD8, 0x00);                       // START_PROCESS
            Cmd(0xE7, 0x06, Enc35(0), Enc35(0));   // FEED_REPEAT
            Cmd(0xE7, 0x38, 0x00);                 // SET_FEED_AUTO_PAUSE
            // Boîte englobante : (X mini, Y mini) puis (X maxi, Y maxi), comme RDCAM.
            // (La 1.0.0.9 inversait les X comme MeerK40t, dont le repère X est retourné : la machine
            //  calculait une largeur négative et signalait un débordement en X.)
            Cmd(0xE7, 0x03, Coord(minX), Coord(minY)); // PROCESS_TOP_LEFT
            Cmd(0xE7, 0x07, Coord(maxX), Coord(maxY)); // PROCESS_BOTTOM_RIGHT
            Cmd(0xE7, 0x50, Coord(minX), Coord(minY)); // DOCUMENT_MIN_POINT
            Cmd(0xE7, 0x51, Coord(maxX), Coord(maxY)); // DOCUMENT_MAX_POINT
            Cmd(0xE7, 0x04, Enc14(1), Enc14(1), Enc14(0), Enc14(0), Enc14(0), Enc14(0), Enc14(0)); // PROCESS_REPEAT
            Cmd(0xE7, 0x05, 0x00);                 // ARRAY_DIRECTION

            int part = 0;
            for (part = 0; part < layers.Count; part++)
            {
                var L = layers[part];
                long[] lb = BoundsUm(L.Paths);
                Cmd(0xC9, 0x04, (byte)part, Speed(L.SpeedMmPerS));        // SPEED_LASER_1_PART
                Cmd(0xC6, 0x31, (byte)part, Power(L.MinPowerPercent));    // MIN_POWER_1_PART
                Cmd(0xC6, 0x32, (byte)part, Power(L.MaxPowerPercent));    // MAX_POWER_1_PART
                Cmd(0xC6, 0x41, (byte)part, Power(L.MinPowerPercent));    // MIN_POWER_2_PART
                Cmd(0xC6, 0x42, (byte)part, Power(L.MaxPowerPercent));    // MAX_POWER_2_PART
                Cmd(0xCA, 0x06, (byte)part, Enc35(L.Color));              // LAYER_COLOR_PART
                Cmd(0xCA, 0x41, (byte)part, 0x00);                        // WORK_MODE_PART = découpe
                Cmd(0xE7, 0x52, (byte)part, Coord(lb[0]), Coord(lb[1]));  // PART_MIN_POINT
                Cmd(0xE7, 0x53, (byte)part, Coord(lb[2]), Coord(lb[3]));  // PART_MAX_POINT
                Cmd(0xE7, 0x61, (byte)part, Coord(lb[0]), Coord(lb[1]));  // PART_MIN_POINT_EX
                Cmd(0xE7, 0x62, (byte)part, Coord(lb[2]), Coord(lb[3]));  // PART_MAX_POINT_EX
            }
            Cmd(0xCA, 0x22, (byte)(layers.Count - 1));  // MAX_LAYER_PART
            Cmd(0xE7, 0x54, 0x00, Coord(0));            // PEN_OFFSET X
            Cmd(0xE7, 0x54, 0x01, Coord(0));            // PEN_OFFSET Y
            Cmd(0xE7, 0x55, 0x00, Coord(0));            // LAYER_OFFSET X
            Cmd(0xE7, 0x55, 0x01, Coord(0));            // LAYER_OFFSET Y
            Cmd(0xF1, 0x03, Coord(0), Coord(0));        // DISPLAY_OFFSET
            Cmd(0xE7, 0x0A, Enc35(0));                  // FEED_INFO
            Cmd(0xEA, 0x00);                            // ARRAY_START
            Cmd(0xE7, 0x60, 0x00);                      // SET_CURRENT_ELEMENT_INDEX
            Cmd(0xE7, 0x0B, 0x00);                      // ARRAY_EN_MIRROR_CUT
            Cmd(0xE7, 0x13, Coord(minX), Coord(minY));  // ARRAY_MIN_POINT
            Cmd(0xE7, 0x17, Coord(maxX), Coord(maxY));  // ARRAY_MAX_POINT
            Cmd(0xE7, 0x23, Coord(0), Coord(0));        // ARRAY_ADD
            Cmd(0xE7, 0x24, 0x00);                      // ARRAY_MIRROR
            // Taille du travail (largeur, hauteur), comme RDCAM : E7 37 puis ARRAY_REPEAT E7 08 (1 x 1 copie).
            Cmd(0xE7, 0x37, Coord(maxX - minX), Coord(maxY - minY));
            Cmd(0xE7, 0x08, Enc14(1), Enc14(1), Coord(maxX - minX), Coord(maxY - minY));

            // --- Corps : une section par couche ---
            long curX = 0, curY = 0;
            for (part = 0; part < layers.Count; part++)
            {
                var L = layers[part];
                if (part > 0) WriteLayerEnd();
                // write_settings
                Cmd(0xCA, 0x02, (byte)part);            // LAYER_NUMBER_PART
                Cmd(0xCA, 0x01, 0x10);                  // LASER_DEVICE_0
                Cmd(0xCA, 0x01, 0x13);                  // AIR_ASSIST_ON (soufflage)
                Cmd(0xC9, 0x02, Speed(L.SpeedMmPerS));  // SPEED_LASER_1
                Cmd(0xC6, 0x12, Enc35(0));              // LASER_ON_DELAY
                Cmd(0xC6, 0x13, Enc35(0));              // LASER_OFF_DELAY
                Cmd(0xC6, 0x01, Power(L.MinPowerPercent)); // MIN_POWER_1
                Cmd(0xC6, 0x02, Power(L.MaxPowerPercent)); // MAX_POWER_1
                Cmd(0xC6, 0x21, Power(L.MinPowerPercent)); // MIN_POWER_2
                Cmd(0xC6, 0x22, Power(L.MaxPowerPercent)); // MAX_POWER_2
                Cmd(0xCA, 0x03, 0x01);                  // EN_LASER_TUBE_START

                foreach (var path in L.Paths)
                {
                    var pts = path.Points.Select(ToUm).ToList();
                    if (path.Closed) pts.Add(pts[0]);
                    Jump(pts[0].Item1, pts[0].Item2, ref curX, ref curY);
                    for (int i = 1; i < pts.Count; i++)
                        Mark(pts[i].Item1, pts[i].Item2, ref curX, ref curY);
                }
            }

            // --- Fin (write_tail, comme RDCAM : ARRAY_END puis BLOCK_END) ---
            Cmd(0xEB);              // ARRAY_END (ouvert par EA 00)
            WriteLayerEnd();
            long sum = 0;
            foreach (var by in _buf) sum += by;
            Cmd(0xE5, 0x05, Enc35(sum + 0xD7));  // SET_FILE_SUM (somme des octets non brouillés + EOF)
            Cmd(0xD7);                           // END_OF_FILE
            return _buf.ToArray();
        }

        /// <summary>Construit et brouille le fichier, prêt à être copié sur clé USB.</summary>
        public byte[] Build(IList<RuidaLayer> layers) => BuildPlain(layers).Select(x => _lut[x]).ToArray();

        public void Save(string fileName, IList<RuidaLayer> layers) => File.WriteAllBytes(fileName, Build(layers));

        private void WriteLayerEnd()
        {
            Cmd(0xE7, 0x00);        // BLOCK_END
            Cmd(0xCA, 0x01, 0x00);  // LAYER_END
            Cmd(0xCA, 0x01, 0x30);  // EN_LASER_2_OFFSET_0
        }

        // Déplacement à vide. Le relatif est codé sur 14 bits signés (±8,191 mm) : seul le 1er déplacement est absolu.
        private const long RelStep = 8000;   // pas maxi utilisé (< 8191 µm)

        private void Jump(long x, long y, ref long cx, ref long cy)
        {
            long dx = x - cx, dy = y - cy;
            if (_firstMove) { Cmd(0x88, Coord(x), Coord(y)); _firstMove = false; cx = x; cy = y; return; }
            if (dx == 0 && dy == 0) return;
            // Long déplacement : découpé en pas relatifs (comme RDWorks), plutôt qu'une commande absolue
            foreach (var p in Steps(cx, cy, x, y))
            {
                long sx = p.Item1 - cx, sy = p.Item2 - cy;
                if (sx == 0) Cmd(0x8B, RelCoord(sy));
                else if (sy == 0) Cmd(0x8A, RelCoord(sx));
                else Cmd(0x89, RelCoord(sx), RelCoord(sy));
                cx = p.Item1; cy = p.Item2;
            }
        }

        // Déplacement laser allumé (même découpage en pas relatifs).
        private void Mark(long x, long y, ref long cx, ref long cy)
        {
            if (x == cx && y == cy) return;
            foreach (var p in Steps(cx, cy, x, y))
            {
                long sx = p.Item1 - cx, sy = p.Item2 - cy;
                if (sx == 0) Cmd(0xAB, RelCoord(sy));
                else if (sy == 0) Cmd(0xAA, RelCoord(sx));
                else Cmd(0xA9, RelCoord(sx), RelCoord(sy));
                cx = p.Item1; cy = p.Item2;
            }
        }

        /// <summary>Points intermédiaires (µm) d'un segment, chaque pas restant sous la limite du relatif.</summary>
        private static IEnumerable<Tuple<long, long>> Steps(long x0, long y0, long x1, long y1)
        {
            long dx = x1 - x0, dy = y1 - y0;
            long n = Math.Max(1, (Math.Max(Math.Abs(dx), Math.Abs(dy)) + RelStep - 1) / RelStep);
            for (long i = 1; i <= n; i++)
                yield return i == n ? Tuple.Create(x1, y1)
                    : Tuple.Create(x0 + (long)Math.Round((double)dx * i / n), y0 + (long)Math.Round((double)dy * i / n));
        }

        private static Tuple<long, long> ToUm(Vec2 v) =>
            Tuple.Create((long)Math.Round(v.X * 1000.0), (long)Math.Round(v.Y * 1000.0));

        private static long[] BoundsUm(IEnumerable<Polyline2D> polys)
        {
            var b = Geometry2D.Bounds(polys);
            return b.Select(v => (long)Math.Round(v * 1000.0)).ToArray();
        }

        // ------------------------------------------------------------------
        //  Préparation : passage du plan de projection au repère machine
        // ------------------------------------------------------------------
        /// <summary>
        /// Passage du repère de projection (vue de dessus, X vers la droite, Y vers le haut) au repère machine.
        /// La plupart des machines Ruida ont l'origine en haut à droite, X+ vers la gauche et Y+ vers le bas :
        /// MirrorX = MirrorY = true donne alors la pièce dans le bon sens (rotation de 180°, pas de symétrie réelle).
        /// - Mode zéro machine (absolu) : le coin de la boîte englobante est placé en (0,0).
        /// - Modes relatifs (position actuelle / origine) : le point d'ancrage choisi est placé en (0,0),
        ///   c'est-à-dire sous la tête laser au démarrage. Des coordonnées négatives sont alors normales.
        /// bounds = boîte englobante de TOUT le travail (gravure + découpe) pour garder les couches alignées.
        /// </summary>
        public static Func<Vec2, Vec2> MachineTransform(double[] bounds, bool mirrorX, bool mirrorY, StartMode start, Anchor anchor)
        {
            double minX = bounds[0], minY = bounds[1], w = bounds[2] - bounds[0], h = bounds[3] - bounds[1];
            Func<Vec2, Vec2> basic = v =>
            {
                double x = v.X - minX, y = v.Y - minY;
                if (mirrorX) x = w - x;
                if (mirrorY) y = h - y;
                return new Vec2(x, y);
            };
            if (start == StartMode.MachineZero) return basic;
            int col = (int)anchor % 3, row = (int)anchor / 3;           // row 0 = haut de la pièce (Y max en vue de dessus)
            var a = new Vec2(minX + w * col / 2.0, minY + h * (2 - row) / 2.0);
            Vec2 am = basic(a);
            return v => basic(v) - am;
        }

        public static List<Polyline2D> Transform(List<Polyline2D> polys, Func<Vec2, Vec2> f) =>
            polys.Select(p => new Polyline2D(p.Points.Select(f), p.Closed) { Depth = p.Depth }).ToList();

        /// <summary>Aperçu SVG (même géométrie que le .rd) pour vérification visuelle.</summary>
        public static string ToSvg(List<Polyline2D> polys)
        {
            var b = Geometry2D.Bounds(polys);
            double w = b[2] - b[0] + 2, h = b[3] - b[1] + 2;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(string.Format(ci, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{0}mm\" height=\"{1}mm\" viewBox=\"{2} {3} {0} {1}\">", w, h, b[0] - 1, b[1] - 1));
            sb.AppendLine("<!-- Aperçu LaserRD - Phoebus du F.L.A.L. (repère machine, Y vers le bas) -->");
            int k = 0;
            foreach (var p in polys)
            {
                string pts = string.Join(" ", p.Points.Select(v => string.Format(ci, "{0:0.###},{1:0.###}", v.X, v.Y)));
                string tag = p.Closed ? "polygon" : "polyline";
                sb.AppendLine($"<{tag} points=\"{pts}\" fill=\"none\" stroke=\"red\" stroke-width=\"0.1\"><title>#{++k}</title></{tag}>");
            }
            sb.AppendLine("</svg>");
            return sb.ToString();
        }
    }
}
