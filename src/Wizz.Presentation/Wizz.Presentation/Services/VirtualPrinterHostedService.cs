namespace Wizz.Presentation.Services;

using Microsoft.Extensions.Hosting;
using Wizz.Infrastructure.Printing;

/// <summary>
/// يربط مستمع الطابعة الافتراضية بدورة حياة تطبيق ASP.NET Core، دون إضافة أي حزمة خارجية.
/// </summary>
public sealed class VirtualPrinterHostedService : IHostedService
{
    private readonly VirtualPrinterListener _listener;

    public VirtualPrinterHostedService(VirtualPrinterListener listener)
    {
        _listener = listener;
    }

    public Task StartAsync(CancellationToken cancellationToken) => _listener.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => _listener.StopAsync(cancellationToken);
}
