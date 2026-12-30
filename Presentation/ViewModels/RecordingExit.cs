using Quanta.Core.Interfaces;

namespace Quanta.Presentation.ViewModels;

internal static class RecordingExit
{
    public static async Task<bool> CanExitAsync(IRecordingService service, Func<bool> confirm)
    {
        if (service.State == RecordingState.Idle) return true;
        if (service.State != RecordingState.Stopping && !confirm()) return false;
        return await service.StopAsync() && service.State == RecordingState.Idle;
    }
}
