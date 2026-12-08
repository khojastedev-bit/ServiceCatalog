using System.Globalization;
using System.Text;

namespace ServiceCatalog.Graph;

public sealed record RoutedEdge(GraphEdge Edge, string Path, double MidX, double MidY);

/// <summary>
/// Routes edges as smooth cubic Bézier curves.
/// <list type="bullet">
/// <item>Each end leaves the node side that faces the other end, horizontally, so edges read as S-curves.</item>
/// <item>Ends sharing a node side are spread along it, ordered by where the other end is, so parallel edges stay apart.</item>
/// <item>A curve that would pass behind another visible node is sent through a free horizontal lane between nodes instead,
///       so an edge never looks as if it started or ended at a node it only crosses.</item>
/// </list>
/// </summary>
public static class EdgeRouter
{
    private enum Side { Left, Right }

    private readonly record struct Point(double X, double Y);

    private readonly record struct Segment(Point P0, Point P1, Point P2, Point P3)
    {
        public Point At(double t)
        {
            var u = 1 - t;
            return new Point(
                u * u * u * P0.X + 3 * u * u * t * P1.X + 3 * u * t * t * P2.X + t * t * t * P3.X,
                u * u * u * P0.Y + 3 * u * u * t * P1.Y + 3 * u * t * t * P2.Y + t * t * t * P3.Y);
        }

        public static Segment Line(Point a, Point b) =>
            new(a, new Point(a.X + (b.X - a.X) / 3, a.Y + (b.Y - a.Y) / 3), new Point(a.X + 2 * (b.X - a.X) / 3, a.Y + 2 * (b.Y - a.Y) / 3), b);

        /// <summary>A curve that leaves and arrives horizontally.</summary>
        public static Segment Horizontal(Point a, Point b, double reachA, double reachB) =>
            new(a, new Point(a.X + reachA, a.Y), new Point(b.X + reachB, b.Y), b);
    }

    public static List<RoutedEdge> Route(IReadOnlyDictionary<string, GraphNode> nodes, IEnumerable<GraphEdge> edges)
    {
        var obstacles = nodes.Values.Where(n => !n.IsSection && !n.IsHeading).ToList();
        var plans = new List<(GraphEdge Edge, GraphNode Source, GraphNode Target, Side SourceSide, Side TargetSide)>();
        foreach (var edge in edges)
        {
            if (!nodes.TryGetValue(edge.From, out var source) || !nodes.TryGetValue(edge.To, out var target) || source == target) continue;
            var dx = target.X - source.X;
            var gap = Math.Abs(dx) - (source.Width + target.Width) / 2;
            if (gap > 24)
            {
                plans.Add((edge, source, target, dx > 0 ? Side.Right : Side.Left, dx > 0 ? Side.Left : Side.Right));
            }
            else
            {
                // Same column: leave and enter on the same side and bow outwards.
                var side = Math.Min(source.X, target.X) < 300 ? Side.Left : Side.Right;
                plans.Add((edge, source, target, side, side));
            }
        }

        // Spread the ports on every (node, side), ordered by the position of the opposite end.
        var ports = new Dictionary<(string Node, Side Side), List<(GraphEdge Edge, bool IsSource, double OtherY, double OtherX)>>();
        foreach (var plan in plans)
        {
            Add(ports, (plan.Source.Id, plan.SourceSide), (plan.Edge, true, plan.Target.Y, plan.Target.X));
            Add(ports, (plan.Target.Id, plan.TargetSide), (plan.Edge, false, plan.Source.Y, plan.Source.X));
        }
        var offsets = new Dictionary<(GraphEdge, bool), double>();
        foreach (var ((nodeId, _), list) in ports)
        {
            var node = nodes[nodeId];
            var ordered = list.OrderBy(p => p.OtherY).ThenBy(p => p.OtherX).ToList();
            var usable = node.Height * 0.72;
            for (var i = 0; i < ordered.Count; i++)
            {
                offsets[(ordered[i].Edge, ordered[i].IsSource)] = ordered.Count == 1 ? 0 : -usable / 2 + usable * (i + 0.5) / ordered.Count;
            }
        }

        var laneUse = new Dictionary<int, int>();
        var routed = new List<RoutedEdge>();
        foreach (var (edge, source, target, sourceSide, targetSide) in plans)
        {
            var start = new Point(SideX(source, sourceSide), source.Y + offsets[(edge, true)]);
            var end = new Point(SideX(target, targetSide), target.Y + offsets[(edge, false)]);
            var others = obstacles.Where(o => o != source && o != target).ToList();

            List<Segment> segments;
            if (sourceSide != targetSide)
            {
                var reach = Math.Max(50, Math.Abs(end.X - start.X) * 0.45);
                segments = [Segment.Horizontal(start, end, Normal(sourceSide) * reach, Normal(targetSide) * reach)];
                if (Crosses(segments, others) && Lane(start, end, Normal(sourceSide), others, laneUse) is { } lane) segments = lane;
            }
            else
            {
                var bulge = 60 + Math.Abs(end.Y - start.Y) * 0.22;
                segments = [Segment.Horizontal(start, end, Normal(sourceSide) * bulge, Normal(targetSide) * bulge)];
            }

            var middle = segments[segments.Count / 2].At(0.5);
            routed.Add(new RoutedEdge(edge, ToPath(segments), middle.X, middle.Y));
        }
        return routed;
    }

    /// <summary>
    /// start → turn into a horizontal lane just after the source → run along the lane → turn into the target.
    /// The lane is the free height closest to both ends; returns null when every candidate is blocked.
    /// </summary>
    private static List<Segment>? Lane(Point start, Point end, double direction, List<GraphNode> others, Dictionary<int, int> laneUse)
    {
        var turn = Math.Min(70, Math.Abs(end.X - start.X) / 4);
        var x1 = start.X + direction * turn;
        var x2 = end.X - direction * turn;
        var (low, high) = (Math.Min(x1, x2), Math.Max(x1, x2));
        var span = others.Where(o => o.Right > low && o.Left < high).OrderBy(o => o.Top).ToList();

        var candidates = new List<double> { start.Y, end.Y };
        foreach (var node in span)
        {
            candidates.Add(node.Top - 12);
            candidates.Add(node.Bottom + 12);
        }
        for (var i = 0; i < span.Count; i++)
        {
            for (var j = 0; j < span.Count; j++)
            {
                if (span[j].Top > span[i].Bottom && span[j].Top - span[i].Bottom < 240) candidates.Add((span[i].Bottom + span[j].Top) / 2);
            }
        }

        foreach (var y in candidates.Distinct().OrderBy(y => Math.Abs(y - start.Y) + Math.Abs(y - end.Y)))
        {
            // Edges that share a lane are nudged apart so they stay distinguishable.
            var key = (int)Math.Round(y / 6);
            var used = laneUse.GetValueOrDefault(key);
            var laneY = y + (used % 2 == 0 ? 1 : -1) * ((used + 1) / 2) * 5;
            var a = new Point(x1, laneY);
            var b = new Point(x2, laneY);
            var half = turn / 2;
            List<Segment> path =
            [
                Segment.Horizontal(start, a, direction * half, -direction * half),
                Segment.Line(a, b),
                Segment.Horizontal(b, end, direction * half, -direction * half),
            ];
            if (Crosses(path, others)) continue;
            laneUse[key] = used + 1;
            return path;
        }
        return null;
    }

    private static bool Crosses(List<Segment> segments, List<GraphNode> obstacles)
    {
        const int samples = 28;
        const double margin = 3;
        foreach (var segment in segments)
        {
            for (var i = 1; i < samples; i++)
            {
                var p = segment.At(i / (double)samples);
                foreach (var o in obstacles)
                {
                    if (p.X > o.Left - margin && p.X < o.Right + margin && p.Y > o.Top - margin && p.Y < o.Bottom + margin) return true;
                }
            }
        }
        return false;
    }

    private static string ToPath(List<Segment> segments)
    {
        var builder = new StringBuilder();
        var culture = CultureInfo.InvariantCulture;
        builder.Append(culture, $"M {segments[0].P0.X:0.#} {segments[0].P0.Y:0.#}");
        foreach (var s in segments)
        {
            builder.Append(culture, $" C {s.P1.X:0.#} {s.P1.Y:0.#}, {s.P2.X:0.#} {s.P2.Y:0.#}, {s.P3.X:0.#} {s.P3.Y:0.#}");
        }
        return builder.ToString();
    }

    private static void Add<TKey, TValue>(Dictionary<TKey, List<TValue>> map, TKey key, TValue value) where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        list.Add(value);
    }

    private static double SideX(GraphNode node, Side side) => side == Side.Right ? node.Right : node.Left;

    private static double Normal(Side side) => side == Side.Right ? 1 : -1;
}
