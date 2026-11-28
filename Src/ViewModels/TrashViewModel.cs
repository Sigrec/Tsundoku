using System.Collections.ObjectModel;
using ReactiveUI.SourceGenerators;
using Tsundoku.Models;

namespace Tsundoku.ViewModels;

public sealed partial class TrashViewModel : ViewModelBase
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    public ReadOnlyObservableCollection<TrashedSeries> Trash { get; }
    public int RetentionDays { get; }
    [Reactive] public partial int TrashCount { get; set; }

    private readonly Services.CoverRerenderService _coverService;

    public TrashViewModel(IUserService userService, Services.CoverRerenderService coverService) : base(userService)
    {
        _coverService = coverService;
        Trash = _userService.Trash;
        RetentionDays = _userService.TrashRetentionDays;

        // Keep the header count in sync as items are added/removed.
        if (Trash is System.Collections.Specialized.INotifyCollectionChanged incc)
        {
            incc.CollectionChanged += (_, _) => TrashCount = Trash.Count;
        }
        TrashCount = Trash.Count;
    }

    /// <summary>Restores a series, downloading its cover again if the file was removed while it was in the trash.</summary>
    public void Restore(Guid seriesId)
    {
        Series? series = Trash.FirstOrDefault(t => t.Series.Id == seriesId)?.Series;
        _userService.RestoreSeries(seriesId);
        if (series is not null)
        {
            _ = _coverService.RestoreMissingCoverAsync(series);
        }
    }
    public void Purge(Guid seriesId) => _userService.PurgeSeries(seriesId);
    public void EmptyTrash() => _userService.EmptyTrash();
}
