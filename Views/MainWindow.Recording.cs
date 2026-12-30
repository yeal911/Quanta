using System.ComponentModel;
using Quanta.Domain.Search;
using Quanta.Presentation.Helpers;

namespace Quanta.Views;

public partial class MainWindow
{
    public async Task<bool> StartRecordingFromResult(SearchResult result)
    {
        if (_viewModel.StartingRecording) return false;
        _viewModel.StartingRecording = true;
        try
        {
            var request = _viewModel.PrepareRecording(result);
            if (request == null) return false;
            ToastService.Instance.ShowInfo(LocalizationService.Get("RecordStarting"));
            var overlay = new RecordingOverlayWindow(_recordingService, request.OutputDirectory);
            _recordingOverlay = overlay;
            overlay.Closed += (_, _) =>
            {
                if (ReferenceEquals(overlay, _recordingOverlay)) _recordingOverlay = null;
            };
            if (!await _viewModel.StartRecordingAsync(request))
            {
                if (_recordingOverlay == overlay) overlay.Close();
                return false;
            }
            overlay.Show();
            overlay.ShowRecordingUI();
            return true;
        }
        catch (Exception ex)
        {
            _viewModel.HandleRecordingStartError(ex);
            if (_viewModel.IsRecordingActive) await _viewModel.StopRecordingAsync();
            _recordingOverlay?.Close();
            return false;
        }
        finally { _viewModel.StartingRecording = false; }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_viewModel.StartingRecording || _viewModel.IsRecordingActive)
        {
            e.Cancel = true;
            Dispatcher.BeginInvoke(() => _viewModel.ExitApplicationCommand.Execute(null));
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _clipboardMonitor.Stop();
        _hotkeyManager.Dispose();
        _recordingOverlay?.Close();
        base.OnClosed(e);
    }
}
