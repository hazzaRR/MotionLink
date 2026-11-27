using MotionLink.Models;

namespace MotionLink.Services;

public interface ISwingProcessingService
{
    event Action<Swing>? SwingSaved;
    void StartCapture(int sessionId);
    void StartCapture(int sessionId, Club club, bool isRightHanded);
    void StartCapture(int sessionId, Club club, bool isRightHanded, bool captureDiagnostics);
    Task<int> StopCaptureAsync();
    DiagnosticCapture? TakeDiagnosticCapture();
    DiagnosticReplayResult Replay(DiagnosticCapture capture);
    void ProcessPacket(ImuPacket packet);
}
