using MotionLink.Models;

namespace MotionLink.Repositories;

public interface IMotionLinkRepository
{
    Task InitialiseAsync(CancellationToken stoppingToken = default);
    Task<List<SessionOverview>> GetSessionsAsync(CancellationToken stoppingToken = default);
    Task<Swing?> GetSwingByIdAsync(int id, CancellationToken stoppingToken = default);
    Task<List<Swing>> GetComparableSwingsAsync(Swing swing);
    Task<int> CreateSessionAsync(DateTime dateStart, CancellationToken stoppingToken = default);
    Task<Session?> GetSessionByIdAsync(int id, CancellationToken stoppingToken = default);
    Task<Session?> UpdateSessionAsync(int id, string name, DateTime dateEnd, CancellationToken stoppingToken = default);
    Task<int> DeleteSessionAsync(int sessionId, CancellationToken stoppingToken = default);
    Task<int> DeleteSwingAsync(int swingId, CancellationToken stoppingToken = default);
    Task<List<ImuPacket>> GetRawSwingDataAsync(int swingId, CancellationToken stoppingToken = default);
    Task SaveDetectedSwingAsync(Swing swing);
    Task<List<Club>> GetBagClubsAsync();
    Task<List<Club>> GetClubsAsync();
    Task UpdateClubsAsync(IReadOnlyList<Club> clubs);
    Task<int> CreateSwingAsync(int sessionId, double peakGForce, double PeakRotation, List<ImuPacket> data, CancellationToken stoppingToken = default);
}
