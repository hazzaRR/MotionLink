namespace MotionLink.Models;

public sealed record DiagnosticCapture(int Version, DateTime StartedUtc, bool Truncated, DiagnosticSample[] Samples)
{
    public const int CurrentVersion = 1;
    public const int MaxSamples = 24_000;
}

public readonly record struct DiagnosticSample(DateTime ArrivalTime, long? SensorTimestampMs,
    double Ax, double Ay, double Az, double Gx, double Gy, double Gz,
    double Qw, double Qx, double Qy, double Qz, bool Impact)
{
    public DiagnosticSample(ImuPacket packet) : this(packet.TimeStamp, packet.SensorTimestampMs,
        packet.Ax, packet.Ay, packet.Az, packet.Gx, packet.Gy, packet.Gz,
        packet.Qw, packet.Qx, packet.Qy, packet.Qz, packet.Impact)
    {
    }

    public ImuPacket ToPacket() => new()
    {
        TimeStamp = ArrivalTime,
        SensorTimestampMs = SensorTimestampMs,
        Ax = Ax, Ay = Ay, Az = Az,
        Gx = Gx, Gy = Gy, Gz = Gz,
        Qw = Qw, Qx = Qx, Qy = Qy, Qz = Qz,
        Impact = Impact
    };
}

public sealed record DiagnosticEvent(double ElapsedMs, string Message);

public sealed record DiagnosticReplayResult(int CompletedSwings, string WaitingFor, IReadOnlyList<DiagnosticEvent> Events);
