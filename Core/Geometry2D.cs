// ============================================================================
//  LaserRD - Complément SolidWorks d'export de découpe laser au format Ruida (.rd)
//  Géométrie 2D : chaînage des segments, détection des contours/trous,
//  décalage de kerf, ordre de découpe.
//  Code indépendant de SolidWorks (testable seul).
//  Phoebus du F.L.A.L.
// ============================================================================
using System;
using System.Collections.Generic;
using System.Linq;

namespace LaserRD.Core
{
    /// <summary>Point / vecteur 2D en millimètres.</summary>
    public struct Vec2
    {
        public double X, Y;
        public Vec2(double x, double y) { X = x; Y = y; }
        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator *(Vec2 a, double k) => new Vec2(a.X * k, a.Y * k);
        public double Length => Math.Sqrt(X * X + Y * Y);
        public Vec2 Normalized() { double l = Length; return l < 1e-12 ? new Vec2(0, 0) : new Vec2(X / l, Y / l); }
        public static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
        public static double Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;
        public static double Dist(Vec2 a, Vec2 b) => (a - b).Length;
        public override string ToString() => $"({X:0.###};{Y:0.###})";
    }

    /// <summary>Polyligne 2D (mm). Closed = contour fermé.</summary>
    public class Polyline2D
    {
        public List<Vec2> Points = new List<Vec2>();
        public bool Closed;
        /// <summary>Profondeur d'imbrication : 0 = contour extérieur, 1 = trou, 2 = îlot dans un trou...</summary>
        public int Depth;

        public Polyline2D() { }
        public Polyline2D(IEnumerable<Vec2> pts, bool closed = false) { Points.AddRange(pts); Closed = closed; }

        public Vec2 Start => Points[0];
        public Vec2 End => Points[Points.Count - 1];

        /// <summary>Aire signée (positive si sens trigonométrique).</summary>
        public double SignedArea()
        {
            double a = 0;
            for (int i = 0; i < Points.Count; i++)
            {
                Vec2 p = Points[i], q = Points[(i + 1) % Points.Count];
                a += p.X * q.Y - q.X * p.Y;
            }
            return a / 2.0;
        }

        /// <summary>Test point dans polygone (règle pair-impair).</summary>
        public bool Contains(Vec2 p)
        {
            bool inside = false;
            int n = Points.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vec2 a = Points[i], b = Points[j];
                if (((a.Y > p.Y) != (b.Y > p.Y)) &&
                    (p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X))
                    inside = !inside;
            }
            return inside;
        }

        public Polyline2D Reversed()
        {
            var r = new Polyline2D(Enumerable.Reverse(Points), Closed) { Depth = Depth };
            return r;
        }
    }

    /// <summary>Sens d'application du kerf.</summary>
    public enum KerfSide
    {
        /// <summary>Sur le trait : aucun décalage.</summary>
        On = 0,
        /// <summary>Vers l'extérieur.</summary>
        Out = 1,
        /// <summary>Vers l'intérieur.</summary>
        In = 2
    }

    public static class Geometry2D
    {
        /// <summary>
        /// Assemble des morceaux (arêtes tessellées) en polylignes continues.
        /// Deux extrémités sont considérées identiques si elles sont à moins de tol (mm).
        /// </summary>
        public static List<Polyline2D> Chain(List<Polyline2D> pieces, double tol = 0.01)
        {
            var remaining = pieces.Where(p => p.Points.Count >= 2).Select(p => new Polyline2D(p.Points, p.Closed)).ToList();
            var result = new List<Polyline2D>();

            // Les morceaux déjà fermés (cercle complet...) sont gardés tels quels.
            foreach (var p in remaining.Where(p => p.Closed || Vec2.Dist(p.Start, p.End) < tol).ToList())
            {
                remaining.Remove(p);
                result.Add(CloseLoop(p, tol));
            }

            while (remaining.Count > 0)
            {
                var cur = remaining[0];
                remaining.RemoveAt(0);
                var pts = new List<Vec2>(cur.Points);
                bool extended = true;
                while (extended && Vec2.Dist(pts[0], pts[pts.Count - 1]) >= tol)
                {
                    extended = false;
                    for (int i = 0; i < remaining.Count; i++)
                    {
                        var p = remaining[i];
                        Vec2 head = pts[0], tail = pts[pts.Count - 1];
                        if (Vec2.Dist(tail, p.Start) < tol) { pts.AddRange(p.Points.Skip(1)); }
                        else if (Vec2.Dist(tail, p.End) < tol) { pts.AddRange(Enumerable.Reverse(p.Points).Skip(1)); }
                        else if (Vec2.Dist(head, p.End) < tol) { pts.InsertRange(0, p.Points.Take(p.Points.Count - 1)); }
                        else if (Vec2.Dist(head, p.Start) < tol) { pts.InsertRange(0, Enumerable.Reverse(p.Points).Take(p.Points.Count - 1)); }
                        else continue;
                        remaining.RemoveAt(i);
                        extended = true;
                        break;
                    }
                }
                var poly = new Polyline2D(pts);
                if (Vec2.Dist(poly.Start, poly.End) < tol) poly = CloseLoop(poly, tol);
                result.Add(poly);
            }
            return result;
        }

        /// <summary>Marque la polyligne fermée et supprime le dernier point s'il double le premier.</summary>
        private static Polyline2D CloseLoop(Polyline2D p, double tol)
        {
            var pts = new List<Vec2>(p.Points);
            if (pts.Count > 2 && Vec2.Dist(pts[0], pts[pts.Count - 1]) < tol) pts.RemoveAt(pts.Count - 1);
            return new Polyline2D(RemoveDuplicates(pts, 1e-6), true);
        }

        private static List<Vec2> RemoveDuplicates(List<Vec2> pts, double tol)
        {
            var r = new List<Vec2>();
            foreach (var p in pts)
                if (r.Count == 0 || Vec2.Dist(r[r.Count - 1], p) > tol) r.Add(p);
            return r;
        }

        /// <summary>Calcule la profondeur d'imbrication de chaque contour fermé.</summary>
        public static void ComputeDepths(List<Polyline2D> polys)
        {
            var closed = polys.Where(p => p.Closed && p.Points.Count >= 3).ToList();
            foreach (var p in polys)
            {
                p.Depth = 0;
                if (!p.Closed) continue;
                foreach (var q in closed)
                    if (!ReferenceEquals(p, q) && Math.Abs(q.SignedArea()) > Math.Abs(p.SignedArea()) && q.Contains(p.Points[0]))
                        p.Depth++;
            }
        }

        /// <summary>
        /// Applique le kerf. kerfWidth = largeur de trait mesurée (mm) ; le décalage appliqué vaut kerfWidth/2.
        /// Out : le trait passe à l'extérieur de la matière conservée (la pièce garde sa cote).
        /// In  : le trait passe à l'intérieur.
        /// Si autoHoles = true, les trous (profondeur impaire) sont traités "à l'envers" géométriquement
        /// pour que Out signifie toujours "à côté de la pièce, dans la chute".
        /// Les polylignes ouvertes ne sont pas décalées.
        /// </summary>
        public static List<Polyline2D> ApplyKerf(List<Polyline2D> polys, double kerfWidth, KerfSide side, bool autoHoles)
        {
            ComputeDepths(polys);
            if (side == KerfSide.On || kerfWidth <= 0) return polys;
            double d = kerfWidth / 2.0;
            var result = new List<Polyline2D>();
            foreach (var p in polys)
            {
                if (!p.Closed || p.Points.Count < 3) { result.Add(p); continue; }
                double dist = side == KerfSide.Out ? d : -d;     // + = vers l'extérieur géométrique
                if (autoHoles && p.Depth % 2 == 1) dist = -dist;  // trou : l'extérieur de la pièce est l'intérieur du trou
                var off = OffsetClosed(p, dist);
                off.Depth = p.Depth;
                result.Add(off);
            }
            return result;
        }

        /// <summary>
        /// Décalage d'un contour fermé : dist &gt; 0 vers l'extérieur, &lt; 0 vers l'intérieur.
        /// Méthode des onglets (miter) avec chanfrein si l'angle est trop aigu.
        /// Suffisant pour un kerf de quelques dixièmes de mm ; ne gère pas les auto-intersections.
        /// </summary>
        public static Polyline2D OffsetClosed(Polyline2D poly, double dist)
        {
            var pts = poly.Points;
            // On travaille en sens trigo : la normale extérieure d'une arête p->q est alors à droite.
            bool ccw = poly.SignedArea() > 0;
            if (!ccw) pts = Enumerable.Reverse(pts).ToList();
            int n = pts.Count;
            var outPts = new List<Vec2>();
            double miterLimit = 4.0;
            for (int i = 0; i < n; i++)
            {
                Vec2 prev = pts[(i - 1 + n) % n], cur = pts[i], next = pts[(i + 1) % n];
                Vec2 e1 = (cur - prev).Normalized(), e2 = (next - cur).Normalized();
                Vec2 n1 = new Vec2(e1.Y, -e1.X), n2 = new Vec2(e2.Y, -e2.X); // normales extérieures
                Vec2 bis = (n1 + n2);
                double bl = bis.Length;
                if (bl < 1e-9) { outPts.Add(cur + n1 * dist); continue; } // demi-tour
                bis = bis * (1.0 / bl);
                double cosHalf = Vec2.Dot(bis, n1);
                double miter = cosHalf > 1e-9 ? 1.0 / cosHalf : double.MaxValue;
                if (miter <= miterLimit)
                {
                    outPts.Add(cur + bis * (dist * miter));
                }
                else
                {   // angle très aigu : chanfrein (deux points)
                    outPts.Add(cur + n1 * dist);
                    outPts.Add(cur + n2 * dist);
                }
            }
            if (!ccw) outPts.Reverse();
            return new Polyline2D(outPts, true);
        }

        /// <summary>
        /// Ordre de découpe : contours les plus imbriqués d'abord (trous avant le contour extérieur,
        /// pour que la pièce ne tombe pas avant la fin), puis plus proche voisin pour limiter les déplacements.
        /// Les contours fermés démarrent au sommet le plus proche de la position courante.
        /// </summary>
        public static List<Polyline2D> OrderForCutting(List<Polyline2D> polys)
        {
            var result = new List<Polyline2D>();
            Vec2 pos = new Vec2(0, 0);
            foreach (var group in polys.GroupBy(p => p.Closed ? p.Depth : int.MaxValue).OrderByDescending(g => g.Key))
            {
                var todo = group.ToList();
                while (todo.Count > 0)
                {
                    Polyline2D best = null; double bestD = double.MaxValue; int bestIdx = 0; bool bestRev = false;
                    foreach (var p in todo)
                    {
                        if (p.Closed)
                        {
                            for (int i = 0; i < p.Points.Count; i++)
                            {
                                double dd = Vec2.Dist(pos, p.Points[i]);
                                if (dd < bestD) { bestD = dd; best = p; bestIdx = i; bestRev = false; }
                            }
                        }
                        else
                        {
                            double ds = Vec2.Dist(pos, p.Start), de = Vec2.Dist(pos, p.End);
                            if (ds < bestD) { bestD = ds; best = p; bestRev = false; }
                            if (de < bestD) { bestD = de; best = p; bestRev = true; }
                        }
                    }
                    todo.Remove(best);
                    Polyline2D chosen;
                    if (best.Closed)
                    {
                        var rot = best.Points.Skip(bestIdx).Concat(best.Points.Take(bestIdx)).ToList();
                        chosen = new Polyline2D(rot, true) { Depth = best.Depth };
                    }
                    else chosen = bestRev ? best.Reversed() : best;
                    result.Add(chosen);
                    pos = chosen.Closed ? chosen.Start : chosen.End;
                }
            }
            return result;
        }

        /// <summary>
        /// Remplissage par hachures (gravure de surface) : lignes horizontales espacées de "step" mm,
        /// parcourues en aller-retour. Les contours fermés sont combinés en pair-impair :
        /// un trou dans la face n'est pas gravé. Renvoie des segments (polylignes ouvertes) dans l'ordre de gravure.
        /// </summary>
        public static List<Polyline2D> Hatch(List<Polyline2D> loops, double step)
        {
            var result = new List<Polyline2D>();
            var closed = loops.Where(l => l.Closed && l.Points.Count >= 3).ToList();
            if (closed.Count == 0 || step <= 0) return result;
            var b = Bounds(closed);
            bool leftToRight = true;
            int nLines = (int)Math.Floor((b[3] - b[1]) / step);
            for (int k = 0; k <= nLines; k++)
            {
                double y = b[1] + step / 2 + k * step;
                if (y >= b[3]) break;
                var xs = new List<double>();
                foreach (var l in closed)
                {
                    int n = l.Points.Count;
                    for (int i = 0; i < n; i++)
                    {
                        Vec2 a = l.Points[i], c = l.Points[(i + 1) % n];
                        if ((a.Y > y) != (c.Y > y))
                            xs.Add(a.X + (y - a.Y) * (c.X - a.X) / (c.Y - a.Y));
                    }
                }
                if (xs.Count < 2) continue;
                xs.Sort();
                var segs = new List<Polyline2D>();
                for (int i = 0; i + 1 < xs.Count; i += 2)
                    if (xs[i + 1] - xs[i] > 1e-4)
                        segs.Add(new Polyline2D(new[] { new Vec2(xs[i], y), new Vec2(xs[i + 1], y) }));
                if (!leftToRight)
                {
                    segs.Reverse();
                    segs = segs.Select(sg => sg.Reversed()).ToList();
                }
                result.AddRange(segs);
                leftToRight = !leftToRight;
            }
            return result;
        }

        /// <summary>
        /// Remplissage d'une surface QUELCONQUE à partir de son maillage (triangles projetés en 2D).
        /// Pour chaque ligne de balayage y : chaque triangle coupé par la ligne donne un intervalle [x1 ; x2] ;
        /// la réunion de tous ces intervalles donne exactement les morceaux de ligne situés dans la surface.
        /// Aucun contour à reconstruire : marche pour les faces courbes, les splines, les trous, les îlots...
        /// </summary>
        public static List<Polyline2D> HatchTriangles(List<Vec2[]> tris, double step)
        {
            var result = new List<Polyline2D>();
            if (tris.Count == 0 || step <= 0) return result;
            double minY = tris.Min(t => Math.Min(t[0].Y, Math.Min(t[1].Y, t[2].Y)));
            double maxY = tris.Max(t => Math.Max(t[0].Y, Math.Max(t[1].Y, t[2].Y)));
            // tri des triangles par Y mini pour ne tester que ceux qui peuvent être coupés
            var sorted = tris.Select(t => new { T = t, Y0 = Math.Min(t[0].Y, Math.Min(t[1].Y, t[2].Y)), Y1 = Math.Max(t[0].Y, Math.Max(t[1].Y, t[2].Y)) })
                             .OrderBy(t => t.Y0).ToList();
            bool leftToRight = true;
            int start = 0;
            var active = new List<int>();
            for (double y = minY + step / 2; y < maxY; y += step)
            {
                while (start < sorted.Count && sorted[start].Y0 <= y) active.Add(start++);
                active.RemoveAll(k => sorted[k].Y1 < y);
                var iv = new List<double[]>();
                foreach (int k in active)
                {
                    var t = sorted[k].T;
                    double xa = double.MaxValue, xb = double.MinValue; int hits = 0;
                    for (int e = 0; e < 3; e++)
                    {
                        Vec2 a = t[e], b = t[(e + 1) % 3];
                        if ((a.Y > y) != (b.Y > y))
                        {
                            double x = a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                            xa = Math.Min(xa, x); xb = Math.Max(xb, x); hits++;
                        }
                    }
                    if (hits >= 2) iv.Add(new[] { xa, xb });
                }
                if (iv.Count == 0) continue;
                // réunion des intervalles (les triangles voisins se touchent : tolérance de 1 µm)
                iv.Sort((p, q) => p[0].CompareTo(q[0]));
                var merged = new List<double[]> { iv[0] };
                foreach (var v in iv.Skip(1))
                {
                    var last = merged[merged.Count - 1];
                    if (v[0] <= last[1] + 0.001) last[1] = Math.Max(last[1], v[1]);
                    else merged.Add(new[] { v[0], v[1] });
                }
                var segs = merged.Where(m => m[1] - m[0] > 1e-4)
                                 .Select(m => new Polyline2D(new[] { new Vec2(m[0], y), new Vec2(m[1], y) })).ToList();
                if (!leftToRight) { segs.Reverse(); segs = segs.Select(sg => sg.Reversed()).ToList(); }
                result.AddRange(segs);
                leftToRight = !leftToRight;
            }
            return result;
        }

        /// <summary>Boîte englobante (minX, minY, maxX, maxY).</summary>
        public static double[] Bounds(IEnumerable<Polyline2D> polys)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var p in polys)
                foreach (var v in p.Points)
                {
                    minX = Math.Min(minX, v.X); minY = Math.Min(minY, v.Y);
                    maxX = Math.Max(maxX, v.X); maxY = Math.Max(maxY, v.Y);
                }
            return new[] { minX, minY, maxX, maxY };
        }
    }
}
