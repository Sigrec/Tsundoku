using System.Collections.Frozen;
using System.Reactive.Linq;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using static Tsundoku.Models.Enums.SeriesDemographicModel;
using static Tsundoku.Models.Enums.SeriesFormatModel;
using static Tsundoku.Models.Enums.SeriesGenreModel;
using static Tsundoku.Models.Enums.SeriesStatusModel;

namespace Tsundoku.ViewModels;

public sealed partial class FilterChipViewModel : ReactiveObject
{
    public static readonly string[] AllFields =
    [
        "Rating", "Value", "Read", "CurVolumes", "MaxVolumes", "Missing",
        "Format", "Status", "Demographic", "Series", "Favorite", "Genre",
        "Notes", "Publisher"
    ];

    private static readonly FrozenSet<string> _numericFields =
        new[] { "Rating", "Value", "Read", "CurVolumes", "MaxVolumes", "Missing" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, string[]> _enumValues =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Format"] = Enum.GetNames<SeriesFormat>(),
            ["Status"] = Enum.GetNames<SeriesStatus>(),
            ["Demographic"] = Enum.GetNames<SeriesDemographic>(),
            ["Genre"] = Enum.GetNames<SeriesGenre>(),
            ["Series"] = ["Complete", "InComplete"],
            ["Favorite"] = ["True", "False"],
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly string[] _numericOperators = ["==", ">=", "<=", ">", "<"];
    private static readonly string[] _equalityOnlyOperator = ["=="];
    private static readonly FrozenSet<string> _numericOperatorsSet = _numericOperators.ToFrozenSet(StringComparer.Ordinal);
    private static readonly FrozenSet<string> _equalityOnlyOperatorSet = _equalityOnlyOperator.ToFrozenSet(StringComparer.Ordinal);

    [Reactive] public partial string SelectedField { get; set; }
    [Reactive] public partial string SelectedOperator { get; set; }
    [Reactive] public partial string Value { get; set; }
    [Reactive] public partial bool IsConnectorOr { get; set; }
    [Reactive] public partial bool ShowConnector { get; set; }

    // Computed from SelectedField
    [Reactive] public partial string[] AvailableOperators { get; private set; }
    [Reactive] public partial string[] AvailableValues { get; private set; }
    [Reactive] public partial bool IsValueFreeText { get; private set; }
    private FrozenSet<string> _availableOperatorsSet = _numericOperatorsSet;
    private FrozenSet<string> _availableValuesSet = [];

    public FilterChipViewModel(string field = "Rating", string op = ">=", string value = "0")
    {
        SelectedField = field;
        SelectedOperator = op;
        Value = value;
        ShowConnector = true;

        UpdateFieldDependencies(field);

        this.WhenAnyValue(x => x.SelectedField)
            .DistinctUntilChanged()
            .Subscribe(UpdateFieldDependencies);
    }

    private void UpdateFieldDependencies(string field)
    {
        bool isNumeric = _numericFields.Contains(field);
        AvailableOperators = isNumeric ? _numericOperators : _equalityOnlyOperator;
        _availableOperatorsSet = isNumeric ? _numericOperatorsSet : _equalityOnlyOperatorSet;
        IsValueFreeText = isNumeric || field.Equals("Notes", StringComparison.OrdinalIgnoreCase) || field.Equals("Publisher", StringComparison.OrdinalIgnoreCase);
        AvailableValues = _enumValues.TryGetValue(field, out string[]? vals) ? vals : [];
        _availableValuesSet = AvailableValues.Length > 0 ? AvailableValues.ToFrozenSet(StringComparer.OrdinalIgnoreCase) : [];

        // Reset operator to == if current isn't available
        if (!_availableOperatorsSet.Contains(SelectedOperator))
        {
            SelectedOperator = "==";
        }

        // Reset value if switching between numeric/enum
        if (!IsValueFreeText && AvailableValues.Length > 0 && !_availableValuesSet.Contains(Value))
        {
            Value = AvailableValues[0];
        }
        else if (IsValueFreeText && !isNumeric)
        {
            Value = string.Empty;
        }
    }

    public void ToggleConnector() => IsConnectorOr = !IsConnectorOr;

    public string ToQuerySegment()
    {
        string val = Value;
        if (IsValueFreeText && !_numericFields.Contains(SelectedField) && val.Contains(' '))
        {
            val = $"\"{val}\"";
        }
        return $"{SelectedField}{SelectedOperator}{val}";
    }
}
