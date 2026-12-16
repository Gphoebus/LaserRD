// ============================================================================
//  LaserRD - Extraction de la géométrie SolidWorks et projection 2D
//  Face plane  -> repère 2D (u, v) du plan de projection
//  Arêtes / segments d'esquisse / esquisses / faces -> polylignes 2D en mm
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using LaserRD.Core;

namespace LaserRD
{
    /// <summary>Plan de projection construit depuis une face plane.</summary>
    public class ProjectionPlane
    {
        public double[] Origin = new double[3];
        public double[] N = new double[3], U = new double[3], V = new double[3];

        public static ProjectionPlane FromFace(IFace2 face)
        {
            ISurface surf = (ISurface)face.GetSurface();
            if (!surf.IsPlane())
                throw new InvalidOperationException("La face de projection doit être plane.");
            double[] pp = (double[])surf.PlaneParams; // nx, ny, nz, px, py, pz
            var p = new ProjectionPlane();
            p.Origin = new[] { pp[3], pp[4], pp[5] };
            // face.Normal tient compte du sens de la face (normale sortante de la matière)
            double[] n = (double[])face.Normal;
            p.N = Norm(n);
            // U = projection de l'axe X du modèle sur le plan (ou de Y si la face est perpendiculaire à X)
            double[] axis = Math.Abs(p.N[0]) < 0.9 ? new[] { 1.0, 0, 0 } : new[] { 0, 1.0, 0 };
            double d = Dot(axis, p.N);
            p.U = Norm(new[] { axis[0] - d * p.N[0], axis[1] - d * p.N[1], axis[2] - d * p.N[2] });
            p.V = Cross(p.N, p.U); // (U, V, N) direct : on regarde la face depuis l'extérieur
            return p;
        }

        /// <summary>Plan de projection depuis un plan de référence (ex. "Plan de dessus") : vue selon sa normale.</summary>
        public static ProjectionPlane FromRefPlane(IRefPlane rp)
        {
            var mt = (MathTransform)rp.Transform;
            double[] a = (double[])mt.ArrayData; // 0..2 axe X, 3..5 axe Y, 6..8 axe Z (normale), 9..11 origine
            var p = new ProjectionPlane
            {
                U = Norm(new[] { a[0], a[1], a[2] }),
                N = Norm(new[] { a[6], a[7], a[8] }),
                Origin = new[] { a[9], a[10], a[11] }
            };
            p.V = Cross(p.N, p.U);
            return p;
        }

        /// <summary>Projette un point modèle (m) en 2D (mm).</summary>
        public Vec2 Project(double x, double y, double z)
        {
            double dx = x - Origin[0], dy = y - Origin[1], dz = z - Origin[2];
            return new Vec2((dx * U[0] + dy * U[1] + dz * U[2]) * 1000.0,
                            (dx * V[0] + dy * V[1] + dz * V[2]) * 1000.0);
        }

        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        static double[] Cross(double[] a, double[] b) => new[]
            { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        static double[] Norm(double[] a)
        {
            double l = Math.Sqrt(Dot(a, a));
            return new[] { a[0] / l, a[1] / l, a[2] / l };
        }
    }

    public class GeometryExtractor
    {
        private readonly ISldWorks _app;
        private readonly IMathUtility _math;
        /// <summary>Écart corde/arc maximal pour la discrétisation des courbes (mm).</summary>
        public double ChordTolMm = 0.01;
        /// <summary>
        /// A VÉRIFIER sur SolidWorks : on suppose que ISketchSegment.GetCurve() renvoie une courbe
        /// en coordonnées d'esquisse (exemple API "Evaluate Curves Defined in Sketch Space").
        /// Ne sert que pour les splines / ellipses ; lignes et arcs passent par leurs points.
        /// </summary>
        public bool SketchCurveInSketchSpace = true;

        public List<string> Warnings = new List<string>();

        public GeometryExtractor(ISldWorks app)
        {
            _app = app;
            _math = (IMathUtility)app.GetMathUtility();
        }

        /// <summary>Convertit un objet sélectionné en morceaux de polylignes 2D.</summary>
        public void AddEntity(object obj, ProjectionPlane plane, List<Polyline2D> pieces)
        {
            int before = pieces.Count;
            try { AddEntityCore(obj, plane, pieces); }
            catch (Exception ex)
            {
                Warnings.Add("Entité ignorée (erreur : " + ex.Message + ")");
                Log.Write("AddEntity : " + ex);
            }
            Log.Write("Entité " + (obj?.GetType().Name ?? "null") + " -> " + (pieces.Count - before) + " morceau(x)");
        }

        private void AddEntityCore(object obj, ProjectionPlane plane, List<Polyline2D> pieces)
        {
            switch (obj)
            {
                case IEdge edge:
                    { var pe = FromEdge(edge, plane); if (pe != null) pieces.Add(pe); }
                    break;
                case ISketchSegment seg:
                    var pl = FromSketchSegment(seg, plane);
                    if (pl != null) pieces.Add(pl);
                    break;
                case IFace2 face:
                    foreach (object e in (object[])face.GetEdges() ?? new object[0])
                    {
                        var pe = FromEdge((IEdge)e, plane);
                        if (pe != null) pieces.Add(pe);
                    }
                    break;
                case IFeature feat:
                    var sk = feat.GetSpecificFeature2() as ISketch;
                    if (sk == null) { Warnings.Add("Fonction ignorée (pas une esquisse) : " + feat.Name); break; }
                    object[] segs = (object[])sk.GetSketchSegments();
                    if (segs == null) break;
                    foreach (object s in segs)
                    {
                        var ss = (ISketchSegment)s;
                        if (ss.ConstructionGeometry) continue; // les lignes de construction ne sont pas découpées
                        var p2 = FromSketchSegment(ss, plane);
                        if (p2 != null) pieces.Add(p2);
                    }
                    break;
                default:
                    Warnings.Add("Entité non prise en charge ignorée.");
                    break;
            }
        }

        /// <summary>
        /// Profil de DÉCOUPE à partir d'un mélange de faces, d'arêtes et d'esquisses.
        /// Algorithme d'extraction des arêtes d'une face :
        ///  1. pour chaque face sélectionnée, on parcourt ses boucles (ILoop2 : boucle extérieure + boucles des trous)
        ///     et on compte combien de faces sélectionnées utilisent chaque arête ;
        ///  2. une arête utilisée par 2 faces sélectionnées est une arête INTÉRIEURE (frontière commune) : supprimée,
        ///     on ne garde que le bord de la réunion des faces ;
        ///  3. les arêtes sélectionnées directement sont ajoutées, sans doublon (face + ses arêtes cochées = une seule fois) ;
        ///  4. une face plane vue par la tranche (perpendiculaire au plan de projection) est ignorée avec un avertissement ;
        ///  5. les arêtes qui se projettent en un point (arêtes verticales) sont écartées.
        /// Les morceaux obtenus sont ensuite raboutés (Chain), triés trous / extérieur et décalés du kerf comme des arêtes.
        /// </summary>
        public void AddCutProfile(List<object> objs, ProjectionPlane plane, List<Polyline2D> pieces, out int nFaces, out int nEdges)
        {
            var edges = new List<IEdge>();
            var useCount = new List<int>();
            nFaces = 0;
            foreach (var face in objs.OfType<IFace2>())
            {
                try
                {
                    if (IsSideFace(face, plane))
                    {
                        Warnings.Add("Face vue par la tranche ignorée (choisissez la face du dessus ou ses arêtes).");
                        continue;
                    }
                    nFaces++;
                    foreach (var e in FaceEdges(face))
                    {
                        int k = IndexOfEdge(edges, e);
                        if (k < 0) { edges.Add(e); useCount.Add(1); } else useCount[k]++;
                    }
                }
                catch (Exception ex) { Warnings.Add("Face ignorée (erreur : " + ex.Message + ")"); Log.Write("AddCutProfile face : " + ex); }
            }
            int shared = useCount.Count(c => c > 1);
            if (shared > 0) Log.Write("Profil : " + shared + " arête(s) commune(s) entre faces supprimée(s)");
            var keep = new List<IEdge>();
            for (int i = 0; i < edges.Count; i++) if (useCount[i] == 1) keep.Add(edges[i]);
            // arêtes cochées directement : ajoutées si elles ne sont pas déjà dans le profil (ni supprimées comme arêtes communes)
            foreach (var e in objs.OfType<IEdge>())
                if (IndexOfEdge(edges, e) < 0 && IndexOfEdge(keep, e) < 0) keep.Add(e);
            nEdges = keep.Count;

            foreach (var e in keep)
            {
                int before = pieces.Count;
                try
                {
                    var pe = FromEdge(e, plane);
                    if (pe != null && Length(pe) > 1e-3) pieces.Add(pe);
                }
                catch (Exception ex) { Warnings.Add("Arête ignorée (erreur : " + ex.Message + ")"); Log.Write("AddCutProfile arête : " + ex); }
            }
            // esquisses et segments d'esquisse : traitement habituel
            foreach (var o in objs) if (!(o is IFace2) && !(o is IEdge)) AddEntity(o, plane, pieces);
            Log.Write("Profil de découpe : " + nFaces + " face(s), " + nEdges + " arête(s) -> " + pieces.Count + " morceau(x)");
        }

        /// <summary>Arêtes de toutes les boucles d'une face (extérieure et trous), repli sur GetEdges.</summary>
        private static List<IEdge> FaceEdges(IFace2 face)
        {
            var res = new List<IEdge>();
            object[] loops = face.GetLoops() as object[];
            if (loops != null)
                foreach (object lo in loops)
                {
                    var loop = lo as ILoop2;
                    object[] le = loop?.GetEdges() as object[];
                    if (le != null) foreach (object e in le) if (e is IEdge ed) res.Add(ed);
                }
            if (res.Count == 0)
                foreach (object e in (object[])face.GetEdges() ?? new object[0]) if (e is IEdge ed) res.Add(ed);
            return res;
        }

        /// <summary>Face plane perpendiculaire au plan de projection (son contour se projetterait en traits doublés).</summary>
        private static bool IsSideFace(IFace2 face, ProjectionPlane plane)
        {
            var surf = face.GetSurface() as ISurface;
            if (surf == null || !surf.IsPlane()) return false;
            double[] n = face.Normal as double[];
            if (n == null) return false;
            double l = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
            if (l < 1e-12) return false;
            return Math.Abs((n[0] * plane.N[0] + n[1] * plane.N[1] + n[2] * plane.N[2]) / l) < 0.05;
        }

        private int IndexOfEdge(List<IEdge> list, IEdge e)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], e)) return i;
                try { if (_app.IsSame(list[i], e) == (int)swObjectEquality.swObjectSame) return i; }
                catch { }
            }
            return -1;
        }

        private static double Length(Polyline2D p)
        {
            double s = 0;
            for (int i = 1; i < p.Points.Count; i++) s += Vec2.Dist(p.Points[i - 1], p.Points[i]);
            return s;
        }

        /// <summary>
        /// Maillage d'affichage de la face (triangles calculés par SolidWorks), projeté sur le plan, en mm.
        /// Fonctionne pour toute face : plane, courbe, bords en splines, avec trous...
        /// </summary>
        public List<Vec2[]> FaceTriangles(IFace2 face, ProjectionPlane plane)
        {
            var tris = new List<Vec2[]>();
            float[] f = face.GetTessTriangles(true) as float[];   // true = mètres, sans conversion d'unités
            if (f == null) { Warnings.Add("Maillage de face indisponible (pièce non affichée ?)."); return tris; }
            for (int i = 0; i + 8 < f.Length; i += 9)
            {
                var t = new[]
                {
                    plane.Project(f[i], f[i + 1], f[i + 2]),
                    plane.Project(f[i + 3], f[i + 4], f[i + 5]),
                    plane.Project(f[i + 6], f[i + 7], f[i + 8])
                };
                // triangle vu par la tranche (face perpendiculaire au plan) : sans surface, ignoré
                if (Math.Abs(Vec2.Cross(t[1] - t[0], t[2] - t[0])) > 1e-9) tris.Add(t);
            }
            return tris;
        }

        // ---------------------------- Arêtes ---------------------------------
        /// <summary>
        /// Discrétise une arête. N'utilise PAS CurveParamData (GetCurveParams3) : sur certaines arêtes,
        /// la lecture de UMaxValue fait planter SolidWorks (violation d'accès impossible à intercepter en .NET).
        /// Méthode : GetCurveParams2 (points et paramètres de début/fin) puis GetTessPts entre ces deux points,
        /// avec repli sur un échantillonnage Evaluate2.
        /// </summary>
        private Polyline2D FromEdge(IEdge edge, ProjectionPlane plane)
        {
            ICurve c = edge.GetCurve() as ICurve;
            double[] cp = edge.GetCurveParams2() as double[];
            if (c == null || cp == null || cp.Length < 8)
            {
                Warnings.Add("Arête sans géométrie exploitable ignorée.");
                Log.Write("Arête ignorée : courbe ou paramètres absents");
                return null;
            }
            double[] sp = { cp[0], cp[1], cp[2] }, ep = { cp[3], cp[4], cp[5] };
            double t0 = cp[6], t1 = cp[7];
            var pts = new List<double[]>();
            if (c.IsLine())
            {
                pts.Add(sp); pts.Add(ep);
            }
            else
            {
                double[] tp = c.GetTessPts(ChordTolMm / 1000.0, 0, sp, ep) as double[];
                if (tp != null && tp.Length >= 6)
                    for (int k = 0; k + 2 < tp.Length; k += 3) pts.Add(new[] { tp[k], tp[k + 1], tp[k + 2] });
                // arête fermée (cercle complet...) : GetTessPts peut ne rendre que 1 ou 2 points
                bool closedEdge = Dist3(sp, ep) < 1e-9;
                if (pts.Count < 3 && (closedEdge || pts.Count < 2) && t1 > t0)
                {
                    pts.Clear();
                    pts.AddRange(SampleCurve(c, t0, t1));
                }
            }
            if (pts.Count < 2) { Log.Write("Arête ignorée : discrétisation vide"); return null; }
            var poly = new Polyline2D();
            foreach (var p in pts) poly.Points.Add(plane.Project(p[0], p[1], p[2]));
            return poly;
        }

        private static double Dist3(double[] a, double[] b) =>
            Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));

        /// <summary>Échantillonne une courbe entre deux paramètres (points en m, repère de la courbe).</summary>
        private List<double[]> SampleCurve(ICurve c, double t0, double t1)
        {
            int n;
            if (c.IsLine()) n = 1;
            else
            {
                double len;
                try { len = c.GetLength3(t0, t1) * 1000.0; } catch { len = 100; } // mm
                if (c.IsCircle())
                {
                    double r = ((double[])c.CircleParams)[6] * 1000.0;
                    double step = 2 * Math.Acos(Math.Max(-1, 1 - ChordTolMm / Math.Max(r, 1e-6))); // angle par segment
                    n = (int)Math.Ceiling((len / Math.Max(r, 1e-6)) / Math.Max(step, 1e-3));
                }
                else n = (int)Math.Ceiling(len / 0.2);   // courbes libres : un point tous les 0,2 mm
                n = Math.Max(n, 8);
                n = Math.Min(n, 5000);
            }
            var list = new List<double[]>();
            for (int i = 0; i <= n; i++)
            {
                double t = t0 + (t1 - t0) * i / n;
                double[] e = (double[])c.Evaluate2(t, 0);
                list.Add(new[] { e[0], e[1], e[2] });
            }
            return list;
        }

        // ---------------------------- Esquisses ------------------------------
        private Polyline2D FromSketchSegment(ISketchSegment seg, ProjectionPlane plane)
        {
            ISketch sk = (ISketch)seg.GetSketch();
            MathTransform toModel = sk.Is3D() ? null : (MathTransform)((MathTransform)sk.ModelToSketchTransform).Inverse();
            var sketchPts = new List<double[]>();

            switch ((swSketchSegments_e)seg.GetType())
            {
                case swSketchSegments_e.swSketchLINE:
                {
                    var l = (ISketchLine)seg;
                    sketchPts.Add(Xyz(l.GetStartPoint2()));
                    sketchPts.Add(Xyz(l.GetEndPoint2()));
                    break;
                }
                case swSketchSegments_e.swSketchARC:
                {
                    var a = (ISketchArc)seg;
                    double[] c = Xyz(a.GetCenterPoint2()), s = Xyz(a.GetStartPoint2()), e = Xyz(a.GetEndPoint2());
                    double r = Math.Sqrt((s[0] - c[0]) * (s[0] - c[0]) + (s[1] - c[1]) * (s[1] - c[1]));
                    double a0 = Math.Atan2(s[1] - c[1], s[0] - c[0]);
                    double a1 = Math.Atan2(e[1] - c[1], e[0] - c[0]);
                    int dir = a.GetRotationDir(); // 1 = trigo, -1 = horaire (dans le plan de l'esquisse)
                    double sweep = a1 - a0;
                    bool full = Math.Abs(s[0] - e[0]) < 1e-9 && Math.Abs(s[1] - e[1]) < 1e-9;
                    if (full) sweep = 2 * Math.PI * (dir < 0 ? -1 : 1);
                    else if (dir >= 0) { while (sweep <= 0) sweep += 2 * Math.PI; }
                    else { while (sweep >= 0) sweep -= 2 * Math.PI; }
                    double rmm = r * 1000.0;
                    double step = 2 * Math.Acos(Math.Max(-1, 1 - ChordTolMm / Math.Max(rmm, 1e-6)));
                    int n = Math.Min(5000, Math.Max(8, (int)Math.Ceiling(Math.Abs(sweep) / Math.Max(step, 1e-3))));
                    for (int i = 0; i <= n; i++)
                    {
                        double t = a0 + sweep * i / n;
                        sketchPts.Add(new[] { c[0] + r * Math.Cos(t), c[1] + r * Math.Sin(t), c[2] });
                    }
                    if (sk.Is3D()) Warnings.Add("Arc d'esquisse 3D : approximation dans le plan XY de l'esquisse.");
                    break;
                }
                case swSketchSegments_e.swSketchTEXT:
                    Warnings.Add("Texte d'esquisse ignoré (convertir les entités : Outils > Esquisse > Convertir).");
                    return null;
                default:
                {
                    // Splines, ellipses, paraboles... via la courbe sous-jacente
                    ICurve cv = (ICurve)seg.GetCurve();
                    double t0, t1; bool closed, periodic;
                    if (cv == null || !cv.GetEndParams(out t0, out t1, out closed, out periodic))
                    {
                        Warnings.Add("Segment d'esquisse non pris en charge ignoré.");
                        return null;
                    }
                    var raw = SampleCurve(cv, t0, t1);
                    if (SketchCurveInSketchSpace) sketchPts.AddRange(raw);
                    else
                    {   // déjà en repère modèle
                        var poly0 = new Polyline2D();
                        foreach (var p in raw) poly0.Points.Add(plane.Project(p[0], p[1], p[2]));
                        return poly0;
                    }
                    break;
                }
            }

            var poly = new Polyline2D();
            foreach (var p in sketchPts)
            {
                double[] m = p;
                if (toModel != null)
                {
                    var mp = (MathPoint)_math.CreatePoint(p);
                    mp = (MathPoint)mp.MultiplyTransform(toModel);
                    m = (double[])mp.ArrayData;
                }
                poly.Points.Add(plane.Project(m[0], m[1], m[2]));
            }
            return poly;
        }

        /// <summary>Accepte un tableau de doubles ou un ISketchPoint (selon les méthodes de l'API).</summary>
        private static double[] Xyz(object o)
        {
            if (o is double[] d) return new[] { d[0], d[1], d[2] };
            if (o is ISketchPoint sp) return new[] { sp.X, sp.Y, sp.Z };
            throw new InvalidOperationException("Point d'esquisse illisible.");
        }
    }
}
