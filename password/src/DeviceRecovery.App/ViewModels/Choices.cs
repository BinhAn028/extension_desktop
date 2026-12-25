using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DeviceRecovery.Core;

namespace DeviceRecovery.App.ViewModels;

/// <summary>Một lựa chọn trong nhóm. Chỉ phản ứng khi được chọn: nút khác tự tắt không phải là một câu trả lời.</summary>
public sealed class ChoiceOption(string label, string group, Func<bool> isSelected, Action select) : ObservableObject
{
    public string Label { get; } = label;
    public string Group { get; } = group;

    public bool IsSelected
    {
        get => isSelected();
        set { if (value && !isSelected()) select(); }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsSelected));
}

public sealed class ChoiceGroup(string title, string? hint, IReadOnlyList<ChoiceOption> options)
{
    public string Title { get; } = title;
    public string? Hint { get; } = hint;
    public bool HasHint => Hint is not null;
    public IReadOnlyList<ChoiceOption> Options { get; } = options;

    public void Refresh()
    {
        foreach (var option in Options) option.Refresh();
    }

    /// <summary>Chỉ thêm và bớt phần thay đổi. Dựng lại cả danh sách sẽ làm người dùng bàn phím mất vị trí con trỏ.</summary>
    public static void Sync(ObservableCollection<ChoiceGroup> items, IReadOnlyList<ChoiceGroup> wanted)
    {
        for (var i = items.Count - 1; i >= 0; i--)
            if (!wanted.Contains(items[i])) items.RemoveAt(i);
        for (var i = 0; i < wanted.Count; i++)
            if (i >= items.Count || !ReferenceEquals(items[i], wanted[i])) items.Insert(i, wanted[i]);
        foreach (var group in items) group.Refresh();
    }

    public static ChoiceGroup For<T>(string title, Func<T> get, Action<T> set, params (T Value, string Label)[] options) where T : struct, Enum =>
        new(title, null, [.. options.Select(o => new ChoiceOption(o.Label, title, () => get().Equals(o.Value), () => set(o.Value)))]);
}

/// <summary>Danh sách câu hỏi còn liên quan đến phiên.</summary>
public sealed class QuestionList
{
    private readonly RecoverySession _session;
    private readonly Func<Question, bool> _include;
    private readonly Action _changed;
    private readonly Dictionary<Question, ChoiceGroup> _groups = [];

    public QuestionList(RecoverySession session, Func<Question, bool> include, Action changed)
    {
        _session = session;
        _include = include;
        _changed = changed;
        Sync();
    }

    public ObservableCollection<ChoiceGroup> Items { get; } = [];

    private void Sync()
    {
        var wanted = Questions.All.Where(q => _include(q.Id) && q.Applies(_session)).Select(Group).ToList();
        ChoiceGroup.Sync(Items, wanted);
    }

    private ChoiceGroup Group(QuestionDefinition q)
    {
        if (_groups.TryGetValue(q.Id, out var existing)) return existing;
        var options = q.OptionsFor(_session).Select(o => new ChoiceOption(o.Label, q.Id.ToString(),
            () => _session.HasAnswer(q.Id) && _session.Get(q.Id) == o.Value,
            () => { _session.Set(q.Id, o.Value); Sync(); _changed(); }));
        return _groups[q.Id] = new ChoiceGroup(q.Text, q.Hint, [.. options]);
    }
}
