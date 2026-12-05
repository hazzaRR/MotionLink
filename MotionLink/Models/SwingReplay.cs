using System.Numerics;

namespace MotionLink.Models;

public sealed class SwingReplay
{
    private readonly double[] _times;
    private readonly Quaternion[] _orientations;

    private SwingReplay(double[] times, Quaternion[] orientations, double? top, double? impact)
    {
        _times = times;
        _orientations = orientations;
        Top = top;
        Impact = impact;
    }

    public double Duration => _times[^1];
    public double? Top { get; }
    public double? Impact { get; }

    public static SwingReplay? Create(Swing swing)
    {
        var frames = swing.Data
            .Where(packet => packet.TimeStamp != default)
            .Select(packet => (packet.TimeStamp, Orientation: new Quaternion(
                (float)packet.Qx, (float)packet.Qy, (float)packet.Qz, (float)packet.Qw)))
            .Where(frame => frame.Orientation.LengthSquared() is > 0.5f and < 1.5f)
            .OrderBy(frame => frame.TimeStamp)
            .DistinctBy(frame => frame.TimeStamp)
            .ToArray();
        if (frames.Length < 2)
            return null;

        var address = swing.AddressTime is DateTime addressTime
            ? frames.MinBy(frame => Math.Abs((frame.TimeStamp - addressTime).Ticks))
            : frames[0];
        var addressOrientation = Quaternion.Normalize(address.Orientation);
        var shaftAtAddress = Vector3.Transform(Vector3.UnitX, addressOrientation);
        var heading = MathF.Atan2(shaftAtAddress.Y, shaftAtAddress.X);
        var alignHeading = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -heading);

        // +X points down the shaft. Use gravity at address to set the model head's neutral roll.
        var upAtAddress = Vector3.Transform(Vector3.UnitZ, Quaternion.Conjugate(addressOrientation));
        var headSide = Vector3.Cross(upAtAddress, Vector3.UnitX);
        headSide = headSide.LengthSquared() > 0.001f ? Vector3.Normalize(headSide) : Vector3.UnitY;
        var mountRoll = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.Atan2(headSide.Z, headSide.Y));

        var startTime = frames[0].TimeStamp;
        if (swing.TakeawayTime is DateTime takeaway && takeaway > startTime && takeaway < frames[^1].TimeStamp)
        {
            // Keep the last frame at or before takeaway to avoid dropping the first recorded motion.
            int start = Array.FindLastIndex(frames, frame => frame.TimeStamp <= takeaway);
            frames = frames[start..];
            startTime = frames[0].TimeStamp;
        }
        if (!frames.Any(frame => MathF.Abs(Quaternion.Dot(addressOrientation, Quaternion.Normalize(frame.Orientation))) < 0.999999f))
            return null;

        var times = frames.Select(frame => (frame.TimeStamp - startTime).TotalSeconds).ToArray();
        var orientations = frames.Select(frame => alignHeading * Quaternion.Normalize(frame.Orientation) * mountRoll).ToArray();
        double? Marker(DateTime? time) => time is DateTime value && value >= startTime && value <= frames[^1].TimeStamp
            ? (value - startTime).TotalSeconds
            : null;

        return new SwingReplay(times, orientations, Marker(swing.TopTime), Marker(swing.ImpactTime));
    }

    public Quaternion OrientationAt(double seconds)
    {
        if (seconds <= 0)
            return _orientations[0];
        if (seconds >= Duration)
            return _orientations[^1];

        int next = Array.BinarySearch(_times, seconds);
        if (next >= 0)
            return _orientations[next];

        next = ~next;
        int previous = next - 1;
        var gap = _times[next] - _times[previous];
        var fraction = (float)((seconds - _times[previous]) / gap);
        if (gap > 0.1)
            return fraction < 0.5f ? _orientations[previous] : _orientations[next];

        return Quaternion.Slerp(_orientations[previous], _orientations[next], fraction);
    }
}
