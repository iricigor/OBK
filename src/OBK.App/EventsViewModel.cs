using OBK.App.Localization;
using OBK.Core;
using OBK.Core.Localization;
using System.Windows.Data;
using System.Windows.Input;

namespace OBK.App;

/// <summary>The read-only events agenda for the selected child or all children, read from the local archive.</summary>
public sealed class EventsViewModel : ObservableObject
{
    private readonly LocalStore store;
    private IReadOnlyList<ChildEvents> children = [];
    private (string Url, string Username)[] scope = [];
    private EventAgenda agenda = EventAgenda.Build([], false, false, "", DateOnly.MinValue);
    private ListCollectionView rowsView = new(new List<EventAgendaRow>());
    private EventAgendaRow? selected;
    private string? selectedKey;
    private string search = "";
    private bool showPast;
    private bool showAll;
    private int loadVersion;

    public EventsViewModel(LocalStore store)
    {
        this.store = store;
        ClearSearchCommand = new RelayCommand(_ => Search = "");
    }

    public ICommand ClearSearchCommand { get; }
    public string Title => children.Count switch
    {
        0 => SharedStrings.EventsTitle,
        1 => children[0].Name,
        _ => AppStrings.ScopeAllChildren
    };
    public ListCollectionView RowsView { get => rowsView; private set => Set(ref rowsView, value); }
    public EventAgendaRow? Selected
    {
        get => selected;
        set
        {
            if (!Set(ref selected, value)) return;
            if (value is not null) selectedKey = value.Key;
            Notify(nameof(HasSelection));
        }
    }
    public bool HasSelection => selected is not null;
    public string? SelectedKey => selectedKey;
    public string Search
    {
        get => search;
        set
        {
            if (!Set(ref search, value ?? "")) return;
            Notify(nameof(SearchActive));
            Rebuild();
        }
    }
    public bool SearchActive => search.Length > 0;
    public bool ShowPast { get => showPast; set { if (Set(ref showPast, value)) Rebuild(); } }
    public bool ShowAllSchoolEvents { get => showAll; set { if (Set(ref showAll, value)) Rebuild(); } }
    public IReadOnlyList<EventAgendaRow> Rows => agenda.Rows;
    public string EmptyText => agenda.EmptyText;
    public bool Empty => !agenda.HasRows && agenda.EmptyText.Length > 0;
    public string Notices => string.Join(Environment.NewLine, agenda.Notices);
    public string DownloadedText => agenda.DownloadedAt is { } downloaded
        ? Localized.Format(SharedStrings.EventsDownloaded, EventFormat.Timestamp(downloaded)) : "";

    /// <summary>Reads the scope's cached events; a different set of children starts with a cleared search.</summary>
    public async Task LoadAsync(IReadOnlyList<Login> accounts)
    {
        var version = ++loadVersion;
        var keys = accounts.Select(account => (account.Url, account.Username)).ToArray();
        var loaded = await Task.Run(() => ChildEvents.Load(store, accounts));
        if (version != loadVersion) return;
        if (!keys.SequenceEqual(scope))
        {
            scope = keys;
            search = "";
            selectedKey = null;
            Notify(nameof(Search));
            Notify(nameof(SearchActive));
        }
        children = loaded;
        Notify(nameof(Title));
        Rebuild();
    }

    public void Restore(bool past, bool all, string query, string? key)
    {
        showPast = past;
        showAll = all;
        search = query;
        selectedKey = key;
        Notify(nameof(ShowPast));
        Notify(nameof(ShowAllSchoolEvents));
        Notify(nameof(Search));
        Notify(nameof(SearchActive));
        Rebuild();
    }

    private void Rebuild()
    {
        agenda = EventAgenda.Build(children, showAll, showPast, search, DateOnly.FromDateTime(DateTime.Today));
        var key = selectedKey;
        var view = new ListCollectionView(agenda.Rows.ToList());
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(EventAgendaRow.Group)));
        RowsView = view;
        Selected = agenda.Rows.FirstOrDefault(row => row.Key == key) ?? agenda.Rows.FirstOrDefault();
        Notify(nameof(Rows));
        Notify(nameof(EmptyText));
        Notify(nameof(Empty));
        Notify(nameof(Notices));
        Notify(nameof(DownloadedText));
    }
}
