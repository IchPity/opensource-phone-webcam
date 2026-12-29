namespace PhoneWebcam.App.ViewModels;

/// <summary>One of several options that exclude each other.</summary>
public sealed class Choice(string name, string hint, Action choose) : Observable
{
    private bool _isSelected;

    public string Name { get; } = name;

    public string Hint { get; } = hint;

    /// <summary>Only the user sets this to true through a radio button; the list decides what is selected.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (value && !_isSelected)
            {
                choose();
            }
        }
    }

    internal void Show(bool isSelected) => Set(ref _isSelected, isSelected, nameof(IsSelected));
}

/// <summary>The options for a row of radio buttons.</summary>
public sealed class ChoiceList<T>(Action<T> choose) : Observable
    where T : notnull
{
    private (T Value, string Name, string Hint)[] _options = [];
    private IReadOnlyList<Choice> _items = [];

    public IReadOnlyList<Choice> Items
    {
        get => _items;
        private set
        {
            Set(ref _items, value);
            Notify(nameof(HasAlternatives));
        }
    }

    public bool HasAlternatives => Items.Count > 1;

    /// <summary>Keeps the existing items if nothing changed, so that the keyboard focus stays where it is.</summary>
    public void Offer(IEnumerable<(T Value, string Name, string Hint)> options)
    {
        var newOptions = options.ToArray();
        if (!newOptions.SequenceEqual(_options))
        {
            _options = newOptions;
            Items = [.. newOptions.Select(option => new Choice(option.Name, option.Hint, () => choose(option.Value)))];
        }
    }

    public void Select(T value)
    {
        for (var i = 0; i < _options.Length; i++)
        {
            Items[i].Show(_options[i].Value.Equals(value));
        }
    }
}
