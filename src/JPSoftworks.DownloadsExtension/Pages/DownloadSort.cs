// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadSort : BaseObservable, IFilters
{
    internal const string NameOrder = "name";
    internal const string OldestOrder = "oldest";
    internal const string SizeOrder = "size";

    private static readonly IFilter[] SortItems =
    [
        new Filter { Id = "date", Name = "Date modified (newest first)", Icon = Icons.NewestFirst },
        new Filter { Id = OldestOrder, Name = "Date modified (oldest first)", Icon = Icons.OldestFirst },
        new Filter { Id = NameOrder, Name = "Name", Icon = Icons.SortByName },
        new Filter { Id = SizeOrder, Name = "Largest first", Icon = Icons.SortBySize },
    ];

    private readonly Action<DownloadViewMode> _selectLayout;
    private readonly Action _refreshSort;
    private DownloadViewMode _layout;
    private string _sortId = "date";

    internal DownloadSort(Action<DownloadViewMode> selectLayout, Action refreshSort)
    {
        this._selectLayout = selectLayout;
        this._refreshSort = refreshSort;
    }

    public string CurrentFilterId
    {
        get
        {
            return this._sortId;
        }
        set
        {
            if (SortItems.Any(item => item.Id == value))
            {
                if (this.SetProperty(ref this._sortId, value))
                {
                    this._refreshSort();
                }
            }
            else if (DownloadLayoutPickerPage.Choices.FirstOrDefault(choice => choice.Id == value) is { } selected)
            {
                this._selectLayout(selected.Mode);
            }
        }
    }

    public IFilterItem[] GetFilters()
    {
        var activeLayout = this._layout;
        return
        [
            .. SortItems,
            new Separator(),
            .. DownloadLayoutPickerPage.Choices.Select(choice => new Filter
            {
                Id = choice.Id,
                Name = $"View as {choice.Mode.ToString().ToLowerInvariant()}" + (choice.Mode == activeLayout ? " (current)" : ""),
                Icon = choice.Icon,
            }),
        ];
    }

    internal bool UpdateLayout(DownloadViewMode mode)
    {
        if (this._layout == mode)
        {
            return false;
        }

        this._layout = mode;
        return true;
    }
}
