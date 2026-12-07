using System.Windows;

namespace Novelsoul;

/// <summary>
/// Deterministic force-directed layout used by the relationship graph. The computation is pure and
/// thread-safe so the window can run it on a worker and discard results for stale drafts. It is
/// inspired by the force-simulation model described in d3-force's README (charge, link, collision,
/// centring) but implemented here for WPF without any copied code or browser runtime.
/// </summary>
public static class ForceLayout
{
    public const double NodeRadius = GraphSurface.NodeRadius;
    public const double LinkDistance = 176;
    public const double Repulsion = 11000;
    public const double Collision = 96;
    public const double CenterPull = 0.009;

    /// <summary>
    /// Computes stable positions. <paramref name="starts"/> supplies current positions; missing ids
    /// receive a deterministic golden-angle seed ordered by their id, so the same draft always
    /// starts from the same picture. Pinned ids never move.
    /// </summary>
    public static Dictionary<Guid, Point> Compute(
        IReadOnlyList<Guid> ids,
        IReadOnlyList<(Guid Source, Guid Target)> links,
        IReadOnlyDictionary<Guid, Point> starts,
        IReadOnlySet<Guid> pinned,
        CancellationToken token,
        int maxIterations = 260,
        double timeBudgetMilliseconds = 900)
    {
        var ordered = ids.Distinct().OrderBy(id => id.ToString("N"), StringComparer.Ordinal).ToList();
        int count = ordered.Count;
        if (count == 0) return new Dictionary<Guid, Point>();

        var index = new Dictionary<Guid, int>(count);
        var points = new Point[count];
        var velocities = new Vector[count];
        var fixedFlags = new bool[count];
        for (int i = 0; i < count; i++)
        {
            Guid id = ordered[i];
            index[id] = i;
            points[i] = starts.TryGetValue(id, out Point start)
                ? start
                : Seed(i);
            fixedFlags[i] = pinned.Contains(id);
        }

        var edges = new List<(int Source, int Target)>(links.Count);
        foreach ((Guid source, Guid target) in links)
        {
            if (source == target) continue;
            if (index.TryGetValue(source, out int a) && index.TryGetValue(target, out int b))
                edges.Add((a, b));
        }

        double cell = Math.Max(4, Collision + NodeRadius);
        int columns = (int)Math.Ceiling(Math.Sqrt(count));
        var hash = new Dictionary<(int, int), List<int>>(count * 2);
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        int iteration = 0;
        for (; iteration < maxIterations; iteration++)
        {
            if (token.IsCancellationRequested) break;
            if (iteration % 8 == 0 && stopwatch.ElapsedMilliseconds > timeBudgetMilliseconds) break;

            // Local repulsion through a uniform grid keeps 500+ nodes affordable.
            hash.Clear();
            for (int i = 0; i < count; i++)
            {
                var key = ((int)Math.Floor(points[i].X / cell), (int)Math.Floor(points[i].Y / cell));
                if (!hash.TryGetValue(key, out List<int>? bucket)) hash[key] = bucket = new List<int>(4);
                bucket.Add(i);
            }
            for (int i = 0; i < count; i++)
            {
                int cx = (int)Math.Floor(points[i].X / cell);
                int cy = (int)Math.Floor(points[i].Y / cell);
                for (int gx = cx - 1; gx <= cx + 1; gx++)
                {
                    for (int gy = cy - 1; gy <= cy + 1; gy++)
                    {
                        if (!hash.TryGetValue((gx, gy), out List<int>? bucket)) continue;
                        foreach (int j in bucket)
                        {
                            if (j <= i) continue;
                            Vector delta = points[i] - points[j];
                            double distance = Math.Max(1, delta.Length);
                            if (distance > Collision * 2.4) continue;
                            double force = Repulsion / (distance * distance);
                            if (distance < Collision)
                                force += (Collision - distance) * 0.09;
                            Vector push = delta / distance * Math.Min(force, 18);
                            if (!fixedFlags[i]) velocities[i] += push;
                            if (!fixedFlags[j]) velocities[j] -= push;
                        }
                    }
                }
            }

            foreach ((int a, int b) in edges)
            {
                Vector delta = points[b] - points[a];
                double distance = Math.Max(1, delta.Length);
                double force = (distance - LinkDistance) * 0.035;
                Vector pull = delta / distance * force;
                if (!fixedFlags[a]) velocities[a] += pull;
                if (!fixedFlags[b]) velocities[b] -= pull;
            }

            double centreX = 0, centreY = 0;
            foreach (Point point in points) { centreX += point.X; centreY += point.Y; }
            centreX /= count;
            centreY /= count;

            double maxMove = 0;
            for (int i = 0; i < count; i++)
            {
                if (fixedFlags[i]) { velocities[i] = new Vector(); continue; }
                Vector centre = new(centreX - points[i].X, centreY - points[i].Y);
                velocities[i] += centre * CenterPull;
                velocities[i] *= 0.82;
                if (velocities[i].Length > 26) velocities[i] = velocities[i] / velocities[i].Length * 26;
                if (velocities[i].Length < 0.02) continue;
                points[i] += velocities[i];
                maxMove = Math.Max(maxMove, velocities[i].Length);
            }
            if (maxMove < 0.32) break;
        }

        // Keep one scene coordinate system. Shifting only the free nodes would tear the graph away
        // from a pinned node; instead leave every coordinate untouched when any node is pinned.
        bool hasPinned = false;
        for (int i = 0; i < count; i++) hasPinned |= fixedFlags[i];
        double minX = double.MaxValue, minY = double.MaxValue;
        if (!hasPinned)
        {
            for (int i = 0; i < count; i++)
            {
                minX = Math.Min(minX, points[i].X);
                minY = Math.Min(minY, points[i].Y);
            }
        }
        var result = new Dictionary<Guid, Point>(count);
        for (int i = 0; i < count; i++)
        {
            Guid id = ordered[i];
            result[id] = hasPinned
                ? points[i]
                : new Point(points[i].X - minX + 40, points[i].Y - minY + 40);
        }
        return result;
    }

    private static Point Seed(int index)
    {
        // Golden-angle spiral: deterministic, stable under sorting, and already collision-sparse.
        double angle = index * 2.399963229728653;
        double radius = 34 * Math.Sqrt(index + 1);
        return new Point(60 + Math.Cos(angle) * radius, 60 + Math.Sin(angle) * radius);
    }
}
