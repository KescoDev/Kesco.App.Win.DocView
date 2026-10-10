using DocView.Application;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

public sealed partial class ProcessEditingArtifactProvider : IEditingStampBitmapEncoder, IStampAdministratorReader
{
    public Task<byte[]> EncodeStampBmpAsync(PageFrame frame, double dpiX, double dpiY, CancellationToken token) =>
        RunStampWorkAsync("Stamp.EncodeBmp", ct => worker.EncodeStampBmpAsync(frame, dpiX, dpiY, ct), token);
    public Task<bool> IsDomainAdministratorAsync(CancellationToken token) =>
        RunStampWorkAsync("Stamp.DomainAdministrator", ct => worker.IsDomainAdministratorAsync(ct), token);
}
