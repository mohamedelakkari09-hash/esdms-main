using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Geo;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>إنشاء حادث جديد — شاشة إنشاء حادث with إحداثيات.</summary>
public sealed partial class CreateIncidentViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1400, "CreateIncidentActionFailed"),
            "Create incident action failed: {Action}");

    private readonly IIncidentService _incidents;
    private readonly IGeocodingService _geocoding;
    private readonly ISessionService _session;
    private readonly INavigationService _navigation;
    private readonly ILogger<CreateIncidentViewModel> _logger;

    public CreateIncidentViewModel(
        IIncidentService incidents,
        IGeocodingService geocoding,
        ISessionService session,
        INavigationService navigation,
        ILogger<CreateIncidentViewModel> logger)
    {
        _incidents = incidents ?? throw new ArgumentNullException(nameof(incidents));
        _geocoding = geocoding ?? throw new ArgumentNullException(nameof(geocoding));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.CreateIncident;

    public override string Title => "إنشاء حادث";

    /// <summary>خيارات الخطورة للتسجيل.</summary>
    public IReadOnlyList<SeverityChoice> SeverityOptions { get; } =
    [
        new(SeverityLevel.Low, "منخفض"),
        new(SeverityLevel.Medium, "متوسط"),
        new(SeverityLevel.High, "عاجل"),
        new(SeverityLevel.Critical, "طارئ"),
    ];

    public ObservableCollection<GeoResult> GeoResults { get; } = [];

    [ObservableProperty]
    private Guid? incidentTypeId;

    [ObservableProperty]
    private string incidentTitle = string.Empty;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    private string address = string.Empty;

    [ObservableProperty]
    private string lat = string.Empty;

    [ObservableProperty]
    private string lon = string.Empty;

    [ObservableProperty]
    private SeverityLevel severity = SeverityLevel.Medium;

    [ObservableProperty]
    private string geoQuery = string.Empty;

    [RelayCommand]
    private async Task CreateAsync()
    {
        var actor = _session.Current;
        if (actor is null)
        {
            SetError("لم يتم تسجيل الدخول.");
            return;
        }

        if (string.IsNullOrWhiteSpace(IncidentTitle) || string.IsNullOrWhiteSpace(Description))
        {
            SetError("العنوان والوصف مطلوبان.");
            return;
        }

        decimal? lat = null;
        decimal? lon = null;
        if (!string.IsNullOrWhiteSpace(Lat) && decimal.TryParse(Lat, out var parsedLat))
        {
            lat = parsedLat;
        }
        if (!string.IsNullOrWhiteSpace(Lon) && decimal.TryParse(Lon, out var parsedLon))
        {
            lon = parsedLon;
        }

        ClearMessages();
        IsBusy = true;
        try
        {
            var request = new CreateIncidentRequest(
                IncidentTypeId,
                IncidentTitle,
                Description,
                string.IsNullOrWhiteSpace(Address) ? null : Address,
                lat,
                lon,
                Severity);

            var created = await _incidents.CreateAsync(actor.Id, request);
            SetStatus($"تم إنشاء الحادث: {created.ReferenceNo}");
            IncidentTitle = string.Empty;
            Description = string.Empty;
            Address = string.Empty;
            Lat = string.Empty;
            Lon = string.Empty;
            GeoQuery = string.Empty;
            GeoResults.Clear();

            // Navigate to incidents list after creation
            _navigation.Navigate(ScreenRoutes.Incidents);
        }
        catch (ForbiddenException ex)
        {
            SetError(ex.Message);
        }
        catch (DomainException ex)
        {
            SetError(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.create", ex);
            SetError("تعذّر إنشاء الحادث — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SearchAddressAsync()
    {
        if (string.IsNullOrWhiteSpace(GeoQuery))
        {
            return;
        }

        GeoResults.Clear();
        ClearMessages();
        IsBusy = true;
        try
        {
            var results = await _geocoding.SearchAsync(GeoQuery);
            foreach (var r in results)
            {
                GeoResults.Add(r);
            }

            if (GeoResults.Count == 0)
            {
                SetError("لم يتم العثور على نتائج — جرّب عنواناً مختلفاً.");
            }
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "geocoding.search", ex);
            SetError("تعذّر البحث — تحقق من اتصال الإنترنت.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SelectGeoResult(GeoResult? result)
    {
        if (result is null)
        {
            return;
        }

        Lat = result.Lat.ToString("F6");
        Lon = result.Lon.ToString("F6");
        if (string.IsNullOrWhiteSpace(Address))
        {
            Address = result.DisplayName;
        }
        SetStatus($"تم تحديد: {result.DisplayName}");
    }

    [RelayCommand]
    private void SelectOnMap()
    {
        var dialog = new Views.Dialogs.MapPickerDialog();
        if (dialog.ShowDialog() == true && dialog.SelectedLat.HasValue && dialog.SelectedLon.HasValue)
        {
            Lat = dialog.SelectedLat.Value.ToString("F6");
            Lon = dialog.SelectedLon.Value.ToString("F6");
            SetStatus($"تم تحديد الموقع: {dialog.SelectedLat:F6}, {dialog.SelectedLon:F6}");
        }
    }
}

/// <summary>خيار خطورة لتسجيل حادث جديد.</summary>
public sealed record SeverityChoice(SeverityLevel Value, string Label);
