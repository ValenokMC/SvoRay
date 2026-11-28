using System.Collections;
using System.Globalization;

namespace ServiceLib.Common;

/// <summary>
/// What <see cref="SvoRaySettingsEdit.ApplyTo"/> wrote into the config, waiting for the save.
/// The caller saves the config and then calls <see cref="Commit"/>; when the save fails it calls
/// <see cref="Undo"/>, which puts the config back as it was, so a later unrelated save does not
/// write the values after all, and the edit keeps its changes for another try.
/// </summary>
public sealed class SvoRaySettingsApplyResult
{
    private readonly Action _commit;
    private readonly Action _undo;
    private bool _done;

    internal SvoRaySettingsApplyResult(IReadOnlyList<string> writtenKeys, bool reloadsCore, Action commit, Action undo)
    {
        WrittenKeys = writtenKeys;
        ReloadsCore = reloadsCore;
        _commit = commit;
        _undo = undo;
    }

    /// <summary>The settings written, in the order of the edit.</summary>
    public IReadOnlyList<string> WrittenKeys { get; }

    /// <summary>Whether one of them needs a running connection reloaded.</summary>
    public bool ReloadsCore { get; }

    /// <summary>The config was saved: the written values become the loaded ones.</summary>
    public void Commit() => Finish(_commit);

    /// <summary>The config was not saved: the written fields get their previous values back.</summary>
    public void Undo() => Finish(_undo);

    private void Finish(Action action)
    {
        if (_done)
        {
            throw new InvalidOperationException("This write has already been committed or undone.");
        }
        _done = true;
        action();
    }
}

/// <summary>
/// The settings one page shows, edited field by field. A page instance lives for the whole
/// session, and v2rayN's settings view models save every field they loaded, so two pages built on
/// them would put back each other's old values. This edit reads the live config when the page
/// is shown and writes back only the fields the user changed, never one SvoRay sets on connect.
/// </summary>
/// <remarks>
/// Keys are catalog keys (<see cref="SvoRaySettingsCatalog.KeyOf"/>). A key of a list item
/// (Inbound) means its first element, the local inbound v2rayN's own settings edit too. Values
/// are copied in and out, so a list a page changes in place is not the config's list.
/// </remarks>
public sealed class SvoRaySettingsEdit
{
    private readonly List<Entry> _entries;
    private readonly Dictionary<string, Entry> _byKey;

    public SvoRaySettingsEdit(IEnumerable<string> keys)
    {
        _entries = keys.Distinct(StringComparer.Ordinal)
            .Select(key => new Entry(SvoRaySettingsCatalog.Get(key), SvoRaySettingAccess.Resolve(key)))
            .ToList();
        _byKey = _entries.ToDictionary(entry => entry.Setting.Key, StringComparer.Ordinal);
    }

    /// <summary>Raised when a value or the changed state moves.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<SvoRaySetting> Settings => _entries.Select(entry => entry.Setting).ToList();

    public bool HasChanges => _entries.Any(entry => entry.IsChanged);

    public IReadOnlyList<string> ChangedKeys => _entries.Where(entry => entry.IsChanged).Select(entry => entry.Setting.Key).ToList();

    public bool IsChanged(string key) => Find(key).IsChanged;

    public bool IsReadOnly(string key) => Find(key).Setting.SetBySvoRay;

    public bool IsVisible(string key, bool showExpert) => Find(key).Setting.IsVisible(showExpert);

    /// <summary>The type a value of the setting has in the config.</summary>
    public Type ValueType(string key) => Find(key).Access.ValueType;

    /// <summary>
    /// Takes the values from the config. A field the user changed and has not saved keeps the
    /// user's value; every other field shows what the config holds now, whoever wrote it.
    /// </summary>
    public void Load(Config config)
    {
        foreach (var entry in _entries)
        {
            var live = entry.Access.Read(config);
            var keep = entry.IsChanged;
            entry.Original = SvoRaySettingAccess.Copy(live);
            if (!keep)
            {
                entry.Current = SvoRaySettingAccess.Copy(live);
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public object? GetValue(string key) => Find(key).Current;

    /// <summary>
    /// Changes a value. A string is converted to the setting's type ("1500" for a number), so a
    /// text field can be bound straight to it. Throws <see cref="ArgumentException"/> for a value
    /// that does not convert, and <see cref="InvalidOperationException"/> for a setting SvoRay
    /// sets on connect.
    /// </summary>
    public void SetValue(string key, object? value)
    {
        var entry = Find(key);
        if (entry.Setting.SetBySvoRay)
        {
            throw new InvalidOperationException($"{key} is set by SvoRay on every connect and is shown read-only.");
        }
        entry.Current = SvoRaySettingAccess.Copy(SvoRaySettingAccess.Convert(value, entry.Access.ValueType, key));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Puts every changed field back to the value it was loaded with.</summary>
    public void Discard()
    {
        foreach (var entry in _entries)
        {
            entry.Current = SvoRaySettingAccess.Copy(entry.Original);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Writes the changed fields, and only them, into the config; the caller then saves it and
    /// calls <see cref="SvoRaySettingsApplyResult.Commit"/>, or <see cref="SvoRaySettingsApplyResult.Undo"/>
    /// when the save failed. Until then the edit still has its changes.
    /// </summary>
    public SvoRaySettingsApplyResult ApplyTo(Config config)
    {
        var writes = new List<(Entry Entry, object? Before, object? After)>();
        foreach (var entry in _entries.Where(entry => entry.IsChanged && !entry.Setting.SetBySvoRay))
        {
            var before = SvoRaySettingAccess.Copy(entry.Access.Read(config));
            var after = SvoRaySettingAccess.Copy(entry.Current);
            entry.Access.Write(config, SvoRaySettingAccess.Copy(after));
            writes.Add((entry, before, after));
        }

        return new SvoRaySettingsApplyResult(
            writes.Select(write => write.Entry.Setting.Key).ToList(),
            writes.Any(write => write.Entry.Setting.ReloadsCore),
            commit: () =>
            {
                // The value that was saved, not Current: a change made while the save ran stays a change.
                foreach (var (entry, _, after) in writes)
                {
                    entry.Original = SvoRaySettingAccess.Copy(after);
                }
                if (writes.Count > 0)
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            },
            undo: () =>
            {
                foreach (var (entry, before, _) in Enumerable.Reverse(writes))
                {
                    entry.Access.Write(config, SvoRaySettingAccess.Copy(before));
                }
            });
    }

    private Entry Find(string key)
        => _byKey.TryGetValue(key, out var entry)
            ? entry
            : throw new KeyNotFoundException($"'{key}' is not part of this edit.");

    private sealed class Entry(SvoRaySetting setting, SvoRaySettingAccess access)
    {
        public SvoRaySetting Setting { get; } = setting;
        public SvoRaySettingAccess Access { get; } = access;
        public object? Original { get; set; }
        public object? Current { get; set; }
        public bool IsChanged => !SvoRaySettingAccess.ValuesEqual(Original, Current);
    }
}

/// <summary>Reads and writes one "Item.Property" of <see cref="Config"/>.</summary>
internal sealed class SvoRaySettingAccess
{
    private readonly PropertyInfo _item;
    private readonly PropertyInfo _property;
    private readonly bool _firstOfList;

    private SvoRaySettingAccess(PropertyInfo item, PropertyInfo property, bool firstOfList)
    {
        _item = item;
        _property = property;
        _firstOfList = firstOfList;
    }

    public Type ValueType => _property.PropertyType;

    public static SvoRaySettingAccess Resolve(string key)
    {
        var parts = key.Split('.');
        if (parts.Length != 2)
        {
            throw new ArgumentException($"'{key}' is not Item.Property.", nameof(key));
        }
        var item = typeof(Config).GetProperty(parts[0], BindingFlags.Public | BindingFlags.Instance)
            ?? throw new ArgumentException($"Config has no {parts[0]}.", nameof(key));
        var itemType = item.PropertyType;
        var firstOfList = itemType.IsGenericType && itemType.GetGenericTypeDefinition() == typeof(List<>);
        if (firstOfList)
        {
            itemType = itemType.GetGenericArguments()[0];
        }
        var property = itemType.GetProperty(parts[1], BindingFlags.Public | BindingFlags.Instance)
            ?? throw new ArgumentException($"{itemType.Name} has no {parts[1]}.", nameof(key));
        return new SvoRaySettingAccess(item, property, firstOfList);
    }

    public object? Read(Config config)
    {
        var target = Target(config, create: false);
        return target is null ? null : _property.GetValue(target);
    }

    public void Write(Config config, object? value)
    {
        var target = Target(config, create: true)
            ?? throw new InvalidOperationException($"Config has no {_item.Name} item to write {_property.Name} into.");
        _property.SetValue(target, value);
    }

    /// <summary>
    /// The object that holds the property. A missing optional item (Fragment4RayItem) is created
    /// for a write; a list with no element is not, since an inbound is more than one field.
    /// </summary>
    private object? Target(Config config, bool create)
    {
        var item = _item.GetValue(config);
        if (_firstOfList)
        {
            return item is IList { Count: > 0 } list ? list[0] : null;
        }
        if (item is null && create)
        {
            item = Activator.CreateInstance(_item.PropertyType);
            _item.SetValue(config, item);
        }
        return item;
    }

    public static object? Convert(object? value, Type target, string key)
    {
        var underlying = Nullable.GetUnderlyingType(target);
        var nullable = underlying is not null || !target.IsValueType;
        if (value is null || (value is string { Length: 0 } && underlying is not null))
        {
            return nullable
                ? null
                : throw new ArgumentException($"{key} needs a value.", nameof(value));
        }
        if (target.IsInstanceOfType(value))
        {
            return value;
        }

        var type = underlying ?? target;
        try
        {
            if (value is string text)
            {
                var converter = TypeDescriptor.GetConverter(type);
                if (converter.CanConvertFrom(typeof(string)))
                {
                    return converter.ConvertFromInvariantString(text.Trim());
                }
            }
            return System.Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException or NotSupportedException or ArgumentException)
        {
            throw new ArgumentException($"'{value}' is not a valid value for {key}.", nameof(value), ex);
        }
    }

    /// <summary>A list is copied, so neither side shares it; anything else is a value or immutable.</summary>
    public static object? Copy(object? value)
        => value is IList list && value.GetType().IsGenericType
            ? Activator.CreateInstance(value.GetType(), list)
            : value;

    public static bool ValuesEqual(object? a, object? b)
    {
        // An empty text field is "nothing" either way; clearing a field the config holds as null
        // is no change.
        if (a is null or "" && b is null or "")
        {
            return true;
        }
        if (a is null || b is null)
        {
            return a is null && b is null;
        }
        if (a is IEnumerable left and not string && b is IEnumerable right and not string)
        {
            return left.Cast<object?>().SequenceEqual(right.Cast<object?>());
        }
        return a.Equals(b);
    }
}
