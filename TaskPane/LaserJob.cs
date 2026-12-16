// ============================================================================
//  LaserRD - Données d'un travail laser (tracés par document) et export .rd
//  Utilisé par le volet des tâches (LaserPane). Indépendant de l'interface.
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using LaserRD.Core;

namespace LaserRD
{
    /// <summary>Un tracé = un calque du .rd : ses entités SolidWorks, son type de travail et ses réglages.</summary>
    public class JobTrace
    {
        public string Name = "Tracé";
        public bool Engrave;
        public Material Params = new Material();
        public bool Outline = true, InvertHoles = true;
        /// <summary>Références persistantes SolidWorks des entités.</summary>
        public List<object> Refs = new List<object>();
    }

    /// <summary>État d'un document : plan de projection et tracés.</summary>
    public class JobState
    {
        public List<JobTrace> Traces = new List<JobTrace>();
        public int Cur;
        public object ProjRef;
        public string ProjName = "";
        public JobTrace CurTrace => Traces[Math.Max(0, Math.Min(Cur, Traces.Count - 1))];

        private static readonly Dictionary<string, JobState> _states = new Dictionary<string, JobState>(StringComparer.OrdinalIgnoreCase);

        public static string DocKey(IModelDoc2 doc)
        {
            try { return doc == null ? "" : (doc.GetPathName() is string p && p.Length > 0 ? p : doc.GetTitle()) ?? ""; }
            catch { return ""; }
        }

        /// <summary>État du document (créé au premier appel : un tracé Gravure et un tracé Découpe).</summary>
        public static JobState For(string key, Material m)
        {
            if (_states.TryGetValue(key, out var st) && st.Traces.Count > 0) return st;
            st = new JobState { Cur = 1 };
            st.Traces.Add(new JobTrace { Name = "Gravure", Engrave = true, Params = m.Clone() });
            st.Traces.Add(new JobTrace { Name = "Découpe", Engrave = false, Params = m.Clone() });
            _states[key] = st;
            return st;
        }
    }

    /// <summary>Lecture de la sélection, re-sélection et résolution des entités mémorisées.</summary>
    public static class SwSelection
    {
        /// <summary>Entités actuellement sélectionnées dans SolidWorks (références persistantes).</summary>
        public static List<object> Take(ISldWorks app, out int count, out string firstKind)
        {
            var res = new List<object>();
            count = 0; firstKind = "";
            var doc = app.ActiveDoc as IModelDoc2;
            var sel = doc?.SelectionManager as ISelectionMgr;
            if (doc == null || sel == null) return res;
            int n = sel.GetSelectedObjectCount2(-1);
            Log.Write("Volet : lecture de la sélection (" + n + " objet(s))");
            for (int i = 1; i <= n; i++)
            {
                object o = sel.GetSelectedObject6(i, -1);
                if (o == null) continue;
                if (firstKind.Length == 0) firstKind = Kind(o);
                try { object r = doc.Extension.GetPersistReference3(o); if (r != null) { res.Add(r); count++; } }
                catch (Exception ex) { Log.Write("Référence persistante : " + ex.Message); }
            }
            return res;
        }

        public static string Kind(object o)
        {
            if (o is IFace2 f)
            {
                try { return ((ISurface)f.GetSurface()).IsPlane() ? "face plane" : "face"; } catch { return "face"; }
            }
            if (o is IEdge) return "arête";
            if (o is ISketchSegment) return "segment d'esquisse";
            if (o is IFeature ft)
            {
                try { return ft.GetSpecificFeature2() is IRefPlane ? "plan « " + ft.Name + " »" : "esquisse « " + ft.Name + " »"; }
                catch { return "fonction"; }
            }
            return "entité";
        }

        public static List<object> Resolve(ISldWorks app, IEnumerable<object> refs, List<string> warnings)
        {
            var res = new List<object>();
            var doc = app.ActiveDoc as IModelDoc2;
            if (doc == null || refs == null) return res;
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

        /// <summary>Remplace la sélection de SolidWorks par ces entités (pour les montrer).</summary>
        public static int Show(ISldWorks app, IEnumerable<object> refs)
        {
            var doc = app.ActiveDoc as IModelDoc2;
            if (doc == null) return 0;
            var objs = Resolve(app, refs, null);
            doc.ClearSelection2(true);
            var sel = doc.SelectionManager as ISelectionMgr;
            var data = sel?.CreateSelectData();
            int n = 0;
            foreach (var o in objs)
            {
                try
                {
                    bool ok = false;
                    if (o is IFeature f) ok = f.Select2(true, 0);
                    else if (o is ISketchSegment sg) ok = sg.Select4(true, data);
                    else if (o is IEntity e) ok = e.Select4(true, data);
                    if (ok) n++;
                }
                catch (Exception ex) { Log.Write("Montrer : " + ex.Message); }
            }
            doc.GraphicsRedraw2();
            return n;
        }
    }

    /// <summary>Calcul des trajets et écriture du .rd (même algorithme que le panneau PropertyManager).</summary>
    public static class LaserExport
    {
        /// <summary>Couleurs des calques Ruida, comme la palette de RDWorks.</summary>
        public static readonly int[] Palette = { 0xFF0000, 0x0000FF, 0x00A000, 0xFF00FF, 0xFFFF00, 0x00C0FF, 0x0080FF, 0x800080, 0x808080, 0x004080 };
        public static readonly string[] PaletteNames =
            { "rouge", "bleu", "vert", "magenta", "jaune", "cyan", "bleu clair", "violet", "gris", "bleu foncé" };

        private class Job { public JobTrace T; public int Index; public List<Polyline2D> Paths; public string Summary; }

        public class Result
        {
            public bool Ok;
            public string File = "";
            public string Message = "";
        }

        public static Result Run(ISldWorks app, LaserConfig cfg, JobState st, StartMode start, Anchor anchor,
                                 string folder, string name, bool svg)
        {
            var r = new Result();
            Log.Write("Export (volet) : début");
            var doc = app.ActiveDoc as IModelDoc2;
            if (doc == null) { r.Message = "Aucun document actif."; return r; }
            string docPath = doc.GetPathName() ?? "";

            // Plan de projection mémorisé
            if (st.ProjRef == null) { r.Message = "Choisissez d'abord la face ou le plan de projection (étape 1)."; return r; }
            var projWarn = new List<string>();
            object proj = SwSelection.Resolve(app, new[] { st.ProjRef }, projWarn).FirstOrDefault();
            IFace2 face = proj as IFace2;
            IRefPlane refPlane = (proj as IFeature)?.GetSpecificFeature2() as IRefPlane;
            if (face == null && refPlane == null) { r.Message = "Plan de projection introuvable : reprenez la face ou le plan (étape 1)."; return r; }
            ProjectionPlane plane;
            try { plane = face != null ? ProjectionPlane.FromFace(face) : ProjectionPlane.FromRefPlane(refPlane); }
            catch (Exception ex) { r.Message = ex.Message; return r; }
            var ex2 = new GeometryExtractor(app);

            // Aucun tracé rempli : on découpe le contour de la face de projection
            bool anyEnt = st.Traces.Any(t => t.Refs.Count > 0);
            JobTrace defaultCut = null;
            if (!anyEnt)
            {
                defaultCut = st.Traces.FirstOrDefault(t => !t.Engrave);
                if (face == null || defaultCut == null)
                {
                    r.Message = "Aucun tracé ne contient d'entité : choisissez un tracé, puis « Prendre la sélection » avec ses contours (découpe) ou ses surfaces / traits (gravure).";
                    return r;
                }
            }

            var order = st.Traces.Select((t, i) => new { t, i }).OrderBy(x => x.t.Engrave ? 0 : 1).ThenBy(x => x.i).ToList();
            var jobs = new List<Job>();
            int open = 0;
            foreach (var x in order)
            {
                List<object> objs = x.t == defaultCut ? new List<object> { face } : SwSelection.Resolve(app, x.t.Refs, ex2.Warnings);
                if (objs.Count == 0) continue;
                string summary;
                var paths = x.t.Engrave ? EngravePaths(objs, plane, ex2, x.t, out summary)
                                        : CutPaths(objs, plane, ex2, x.t, out summary, ref open);
                Log.Write("Tracé " + x.t.Name + " : " + summary);
                if (paths.Count > 0) jobs.Add(new Job { T = x.t, Index = x.i, Paths = paths, Summary = summary });
                else ex2.Warnings.Add("Tracé « " + x.t.Name + " » : aucune géométrie exploitable.");
            }
            if (jobs.Count == 0) { r.Message = "Aucune géométrie exploitable.\n" + string.Join("\n", ex2.Warnings.Distinct()); return r; }

            var bounds = Geometry2D.Bounds(jobs.SelectMany(j => j.Paths));
            var tr = RuidaWriter.MachineTransform(bounds, cfg.MirrorX, cfg.MirrorY, start, anchor);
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
                    Paths = Enumerable.Repeat(RuidaWriter.Transform(j.Paths, tr), passes).SelectMany(p => p).ToList()
                });
            }
            for (int li = 0; li < layers.Count; li++)
                Log.Write(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Export : calque {0} vitesse {1} mm/s, puissance min {2} % / max {3} %, couleur #{4:X6}",
                    li, layers[li].SpeedMmPerS, layers[li].MinPowerPercent, layers[li].MaxPowerPercent, layers[li].Color));

            folder = (folder ?? "").Trim().Trim('"');
            if (folder.Length == 0) folder = DefaultFolder(cfg, docPath);
            name = (name ?? "").Trim();
            bool hasEng = jobs.Any(j => j.T.Engrave), hasCut = jobs.Any(j => !j.T.Engrave);
            if (name.Length == 0) name = DefaultFileName(docPath, hasEng && hasCut ? 2 : hasEng ? 1 : 0, jobs.Last().T.Params);
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (!name.EndsWith(".rd", StringComparison.OrdinalIgnoreCase)) name += ".rd";
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, name);

            Log.Write("Export : écriture de " + file);
            string tmp = file + ".tmp";
            new RuidaWriter(cfg.Magic) { Start = start }.Save(tmp, layers);
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            if (svg) File.WriteAllText(Path.ChangeExtension(file, ".svg"), RuidaWriter.ToSvg(layers.SelectMany(l => l.Paths).ToList()));
            Log.Write("Export : terminé");

            double jw = bounds[2] - bounds[0], jh = bounds[3] - bounds[1];
            string msg = string.Format("Programme enregistré :\r\n{0}\r\n\r\nDimensions : {1:0.0} x {2:0.0} mm\r\nCalques (ordre d'exécution) :", file, jw, jh);
            int k = 0;
            foreach (var j in jobs) msg += "\r\n" + (++k) + ". " + j.T.Name + " (" + PaletteNames[j.Index % PaletteNames.Length] + ") : " + j.Summary;
            msg += "\r\nDépart : " + (start == StartMode.CurrentPosition ? "position actuelle" : start == StartMode.UserOrigin ? "origine définie" : "zéro machine")
                 + (start == StartMode.MachineZero ? "" : " (" + anchor + ")");
            msg += "\r\nContrôleur : " + cfg.Controller + ", orientation " + cfg.OrientationName;
            if ((cfg.BedWidth > 0 && jw > cfg.BedWidth) || (cfg.BedHeight > 0 && jh > cfg.BedHeight))
                msg += string.Format("\r\nAttention : le travail ({0:0} x {1:0} mm) dépasse la zone de travail ({2:0} x {3:0} mm).", jw, jh, cfg.BedWidth, cfg.BedHeight);
            msg += HeadReport(layers, start);
            if (svg) msg += "\r\nAperçu .svg enregistré.";
            if (open > 0) msg += "\r\nAttention : " + open + " contour(s) ouvert(s) sans kerf.";
            var warn = projWarn.Concat(ex2.Warnings).Distinct().ToList();
            if (warn.Count > 0) msg += "\r\n" + string.Join("\r\n", warn);
            r.Ok = true; r.File = file; r.Message = msg;
            return r;
        }

        /// <summary>
        /// Position de la pièce par rapport à la tête (modes position actuelle / origine) : la machine refuse le travail
        /// (« débordement X / Y ») si la pièce sort de la zone de travail. Repère du .rd : X vers la droite, Y vers l'avant,
        /// zéro machine en haut à gauche.
        /// </summary>
        private static string HeadReport(List<RuidaLayer> layers, StartMode start)
        {
            if (start == StartMode.MachineZero) return "";
            var mb = Geometry2D.Bounds(layers.SelectMany(l => l.Paths));
            double left = Math.Max(0, -mb[0]), right = Math.Max(0, mb[2]), back = Math.Max(0, -mb[1]), front = Math.Max(0, mb[3]);
            var ci = System.Globalization.CultureInfo.CurrentCulture;
            string s = string.Format(ci, "\r\nPar rapport à la tête, la pièce va jusqu'à {0:0.0} mm à gauche, {1:0.0} mm à droite, "
                + "{2:0.0} mm vers le fond et {3:0.0} mm vers l'avant.", left, right, back, front);
            if (left > 0.01 || back > 0.01)
                s += string.Format(ci, "\r\nAttention : placez la tête à au moins {0:0} mm du bord gauche et {1:0} mm du bord du fond. "
                    + "Tête au zéro machine (en haut à gauche, après l'allumage) = débordement : choisissez alors la case en haut à gauche "
                    + "(onglet Configuration).", Math.Ceiling(left), Math.Ceiling(back));
            Log.Write(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Export : pièce / tête : gauche {0:0.0} droite {1:0.0} fond {2:0.0} avant {3:0.0} mm", left, right, back, front));
            return s;
        }

        public static string DefaultFolder(LaserConfig cfg, string docPath)
        {
            if (!string.IsNullOrWhiteSpace(cfg?.SaveFolder)) return cfg.SaveFolder.Trim().Trim('"');
            if (!string.IsNullOrEmpty(docPath)) return Path.GetDirectoryName(docPath);
            return Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), "LaserRD");
        }

        public static string DefaultFileName(string docPath, int work, Material m)
        {
            string baseName = !string.IsNullOrEmpty(docPath) ? Path.GetFileNameWithoutExtension(docPath) : "travail";
            string suffix = work == 0 ? "decoupe" : work == 1 ? "gravure" : "grav-decoupe";
            return baseName + "_" + suffix + "_" + m.Name + "_" + m.Thickness + "mm.rd";
        }

        /// <summary>Gravure : faces remplies de lignes, arêtes / esquisses gravées en trait.</summary>
        private static List<Polyline2D> EngravePaths(List<object> objs, ProjectionPlane plane, GeometryExtractor ex, JobTrace t, out string summary)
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
                var pieces = new List<Polyline2D>();
                ex.AddEntity(fc, plane, pieces);
                var loops = Geometry2D.Chain(pieces, 0.05);
                bool allClosed = loops.Count > 0 && loops.All(l => l.Closed);
                var fill = allClosed ? Geometry2D.Hatch(loops, m.EngraveStepOrDefault) : new List<Polyline2D>();
                if (fill.Count == 0) fill = Geometry2D.HatchTriangles(ex.FaceTriangles(fc, plane), m.EngraveStepOrDefault);
                nFill += fill.Count;
                res.AddRange(fill);
                if (t.Outline) { nOutline += loops.Count; res.AddRange(loops); }
            }
            summary = string.Format("gravure, {0} ligne(s) de remplissage + {1} contour(s) + {2} trait(s), pas {3} mm, x {4} passe(s), {5} mm/s, {6} %",
                nFill, nOutline, nLines, m.EngraveStepOrDefault, m.EngravePassesOrDefault, m.EngraveSpeedOrDefault, m.EngravePowerOrDefault);
            return res;
        }

        /// <summary>Découpe : profil extrait des faces / arêtes, raboutage, kerf, trous d'abord.</summary>
        private static List<Polyline2D> CutPaths(List<object> objs, ProjectionPlane plane, GeometryExtractor ex, JobTrace t, out string summary, ref int open)
        {
            var m = t.Params;
            var pieces = new List<Polyline2D>();
            int nFaces, nEdges;
            ex.AddCutProfile(objs, plane, pieces, out nFaces, out nEdges);
            var loops = Geometry2D.Chain(pieces, 0.01);
            open += loops.Count(l => !l.Closed);
            var kerfed = Geometry2D.ApplyKerf(loops, m.Kerf, m.Side, t.InvertHoles);
            string src = nFaces > 0 ? string.Format(" (profil de {0} face(s), {1} arête(s))", nFaces, nEdges) : "";
            summary = string.Format("découpe, {0} contour(s){6} x {1} passe(s), {2} mm/s, {3} %, kerf {4} {5}",
                loops.Count, m.CutPassesOrDefault, m.Speed, m.Power, m.Kerf, m.KerfSide, src);
            return Geometry2D.OrderForCutting(kerfed);
        }
    }
}
