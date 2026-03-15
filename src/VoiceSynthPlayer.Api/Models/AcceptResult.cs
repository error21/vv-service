namespace VoiceSynthPlayer.Models;

public readonly record struct AcceptResult(bool IsSuccess, Guid JobId, string? ErrorMessage)
{
    public static AcceptResult Success(Guid jobId) => new(true, jobId, null);
    public static AcceptResult Failure(string message) => new(false, Guid.Empty, message);
}
