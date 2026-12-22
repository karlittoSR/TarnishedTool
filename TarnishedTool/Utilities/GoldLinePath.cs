using System;
using System.Collections.Generic;
using System.Numerics;
using TarnishedTool.Interfaces;
using TarnishedTool.Models;

namespace TarnishedTool.Utilities;

// One point of a Segment Timer attempt: where the player was at a given time of the run.
// World is in map space: absolute overworld coordinates, or block coordinates elsewhere.
// Frame says which space, so points from different maps are never joined.
public readonly struct PathSample(uint timeMs, uint frame, Vector3 world)
{
    public uint TimeMs { get; } = timeMs;
    public uint Frame { get; } = frame;
    public Vector3 World { get; } = world;

    public static PathSample From(uint timeMs, Position position) =>
        new(timeMs, FrameOf(position.BlockId), PositionUtils.ToAbsolute(position.Coords, position.BlockId));

    // All overworld blocks of one area share a space; any other block is its own.
    public static uint FrameOf(uint blockId)
    {
        byte area = (byte)((blockId >> 24) & 0xFF);
        return PositionUtils.IsOverworld(area) ? (uint)area << 24 | 0xFFFFFF : blockId;
    }
}

// Shows the gold attempt's path in game, revealed at the pace it was run.
public sealed class GoldLinePath(IGoldLineService goldLine)
{
    // The line floats a little above the feet so it does not sink into the ground.
    private static readonly Vector3 Lift = new(0, 0.1f, 0);

    // Vertices are dropped while the path stays within this distance of a straight segment.
    private const float Tolerance = 0.05f;

    // The tip moves at constant speed along a segment, so a segment also ends where the
    // run sped up, slowed down or stopped by more than this.
    private const float PaceTolerance = 0.3f;
    private const float MaxSegmentLength = 30f;

    // Physics space moves when the game recenters the world; smaller changes are
    // read-timing noise between the two position fields and are ignored.
    private const float RecenterThreshold = 0.5f;

    private IReadOnlyList<PathSample> _source;
    private List<PathSample> _vertices;
    private bool _uploaded;
    private uint _uploadedFrame;
    private Vector3 _uploadedOffset;

    public bool IsSupported => goldLine.IsSupported;

    // elapsedMs: how far into the gold run to draw; null draws all of it.
    public void Show(IReadOnlyList<PathSample> path, Position player, Vector3 playerPhysics, uint? elapsedMs)
    {
        if (path == null || path.Count < 2)
        {
            Hide();
            return;
        }

        if (!ReferenceEquals(path, _source))
        {
            _source = path;
            _vertices = Compact(path, goldLine.MaxVertices);
            _uploaded = false;
        }

        uint frame = PathSample.FrameOf(player.BlockId);
        Vector3 offset = playerPhysics - PositionUtils.ToAbsolute(player.Coords, player.BlockId);
        if (!_uploaded || !goldLine.IsRunning || frame != _uploadedFrame ||
            Vector3.Distance(offset, _uploadedOffset) > RecenterThreshold)
        {
            var physics = new List<Vector4>(_vertices.Count);
            foreach (var v in _vertices)
                physics.Add(v.Frame == frame ? new Vector4(v.World + offset + Lift, 1f) : Vector4.Zero);
            goldLine.SetVertices(physics);
            _uploaded = true;
            _uploadedFrame = frame;
            _uploadedOffset = offset;
        }

        if (elapsedMs == null)
        {
            goldLine.SetProgress(_vertices.Count, null);
            return;
        }

        // Vertices already passed at this time, then a moving tip between the last
        // of them and the next one, so the line grows smoothly.
        uint t = elapsedMs.Value;
        int count = CountReached(t);
        Vector3? head = null;
        if (count > 0 && count < _vertices.Count)
        {
            var a = _vertices[count - 1];
            var b = _vertices[count];
            if (a.Frame == frame && b.Frame == frame && b.TimeMs > a.TimeMs)
            {
                float f = (float)(t - a.TimeMs) / (b.TimeMs - a.TimeMs);
                head = Vector3.Lerp(a.World, b.World, f) + _uploadedOffset + Lift;
            }
        }
        goldLine.SetProgress(count, head);
    }

    public void Hide() => goldLine.Hide();

    // Forget the uploaded vertices (game restarted or a new thread).
    public void Reset()
    {
        _source = null;
        _vertices = null;
        _uploaded = false;
    }

    private int CountReached(uint t)
    {
        int lo = 0, hi = _vertices.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (_vertices[mid].TimeMs <= t) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    // The vertices the line needs: what is drawn, and what a saved PB stores.
    public static List<PathSample> Compact(IReadOnlyList<PathSample> samples, int maxVertices = 4096)
    {
        if (samples == null || samples.Count < 2) return samples == null ? null : new List<PathSample>(samples);

        float tolerance = Tolerance;
        while (true)
        {
            var result = Simplify(samples, tolerance);
            if (result.Count <= maxVertices || tolerance > 50f) return result.Count <= maxVertices
                ? result
                : result.GetRange(0, maxVertices);
            tolerance *= 2;
        }
    }

    // Keeps a vertex only where the path leaves the straight line from the previous one.
    private static List<PathSample> Simplify(IReadOnlyList<PathSample> s, float tolerance)
    {
        var result = new List<PathSample> { s[0] };
        int anchor = 0;
        for (int i = 1; i < s.Count; i++)
        {
            if (s[i].Frame != s[anchor].Frame)
            {
                if (i - 1 > anchor) result.Add(s[i - 1]);
                result.Add(s[i]);
                anchor = i;
                continue;
            }

            if (!Covers(s, anchor, i, tolerance))
            {
                result.Add(s[i - 1]);
                anchor = i - 1;
            }
        }

        if (anchor != s.Count - 1) result.Add(s[s.Count - 1]);
        return result;
    }

    private static bool Covers(IReadOnlyList<PathSample> s, int from, int to, float tolerance)
    {
        Vector3 a = s[from].World, b = s[to].World;
        Vector3 ab = b - a;
        float length2 = ab.LengthSquared();
        if (length2 > MaxSegmentLength * MaxSegmentLength) return false;

        uint t0 = s[from].TimeMs;
        float duration = s[to].TimeMs - t0;
        float paceTolerance = Math.Max(PaceTolerance, tolerance);
        for (int k = from + 1; k < to; k++)
        {
            Vector3 p = s[k].World;
            float f = length2 > 0 ? Math.Max(0, Math.Min(1, Vector3.Dot(p - a, ab) / length2)) : 0;
            if (Vector3.Distance(p, a + ab * f) > tolerance) return false;

            float paced = duration > 0 ? (s[k].TimeMs - t0) / duration : 0;
            if (Vector3.Distance(p, a + ab * paced) > paceTolerance) return false;
        }
        return true;
    }
}
