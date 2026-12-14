using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace PPM03;

public partial class ArchiveWindow : Window
{
    private static readonly string[] FixedColumns = ["Узел", "Подтип оборудования", "Дата измерения"];
    private readonly List<ColumnOption> _columnOptions = [];
    private readonly string _username;
    private IReadOnlyList<MeasurementRecord> _records = [];

    public ArchiveWindow(string username)
    {
        InitializeComponent();
        _username = username;
        UserText.Text = $"Пользователь: {username}";
        Loaded += ArchiveWindow_Loaded;
    }

    private void OpenAnalysisButton_Click(object sender, RoutedEventArgs e)
    {
        var analysisWindow = new AnalysisWindow(_username);
        Application.Current.MainWindow = analysisWindow;
        analysisWindow.Show();
        Close();
    }

    private async void ArchiveWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            NodeComboBox.ItemsSource = new[] { "Все узлы" }.Concat(await DatabaseService.GetNodesAsync()).ToArray();
            SubtypeComboBox.ItemsSource = new[] { "Все типы" }.Concat(await DatabaseService.GetEquipmentSubtypesAsync()).ToArray();
            NodeComboBox.SelectedIndex = 0;
            SubtypeComboBox.SelectedIndex = 0;
            await ApplyFiltersAsync();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось загрузить архив: {exception.Message}",
                "Ошибка базы данных",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Close();
        }
    }

    private async void ApplyFiltersButton_Click(object sender, RoutedEventArgs e)
    {
        await ApplyFiltersAsync();
    }

    private async void ResetFiltersButton_Click(object sender, RoutedEventArgs e)
    {
        NodeComboBox.SelectedIndex = 0;
        SubtypeComboBox.SelectedIndex = 0;
        FromDatePicker.SelectedDate = null;
        ToDatePicker.SelectedDate = null;
        await ApplyFiltersAsync();
    }

    private async Task ApplyFiltersAsync()
    {
        if (FromDatePicker.SelectedDate is DateTime fromDate
            && ToDatePicker.SelectedDate is DateTime toDate
            && fromDate.Date > toDate.Date)
        {
            MessageBox.Show(
                "Начальная дата не может быть позже конечной.",
                "Проверьте период",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        try
        {
            _records = await DatabaseService.GetMeasurementsAsync(
                NodeComboBox.SelectedIndex > 0 ? NodeComboBox.SelectedItem?.ToString() : null,
                SubtypeComboBox.SelectedIndex > 0 ? SubtypeComboBox.SelectedItem?.ToString() : null,
                FromDatePicker.SelectedDate,
                ToDatePicker.SelectedDate);
            BuildColumnsAndRows();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось применить фильтры: {exception.Message}",
                "Ошибка базы данных",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void BuildColumnsAndRows()
    {
        var attributes = GetAttributeNames(_records);
        var existingOptions = _columnOptions.ToDictionary(option => option.Name, option => option.IsVisible);
        _columnOptions.Clear();
        _columnOptions.AddRange(FixedColumns.Select(name => new ColumnOption(name, true)));
        _columnOptions.AddRange(attributes.Select(name => new ColumnOption(
            name,
            existingOptions.TryGetValue(name, out var isVisible) ? isVisible : true)));

        ColumnOptionsList.ItemsSource = _columnOptions.Select(option =>
        {
            var checkBox = new CheckBox
            {
                Content = option.Name,
                IsChecked = option.IsVisible,
                Margin = new Thickness(2, 4, 2, 4),
                Foreground = System.Windows.Media.Brushes.Black
            };
            checkBox.Checked += (_, _) => SetColumnVisibility(option.Name, true);
            checkBox.Unchecked += (_, _) => SetColumnVisibility(option.Name, false);
            return checkBox;
        }).ToArray();

        var table = new DataTable();
        table.Locale = CultureInfo.CurrentCulture;
        table.Columns.Add("Узел", typeof(string));
        table.Columns.Add("Подтип оборудования", typeof(string));
        table.Columns.Add("Дата измерения", typeof(DateTime));
        var attributeTypes = attributes.ToDictionary(
            attribute => attribute,
            attribute => GetAttributeColumnType(attribute, _records),
            StringComparer.Ordinal);
        foreach (var attribute in attributes)
        {
            table.Columns.Add(attribute, attributeTypes[attribute]);
        }

        foreach (var record in _records)
        {
            using var document = JsonDocument.Parse(record.AttributesJson);
            var row = table.NewRow();
            row["Узел"] = record.Node;
            row["Подтип оборудования"] = record.EquipmentSubtype;
            row["Дата измерения"] = record.MeasuredAt.LocalDateTime;

            foreach (var attribute in attributes)
            {
                if (!document.RootElement.TryGetProperty(attribute, out var value)
                    || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                {
                    row[attribute] = DBNull.Value;
                    continue;
                }

                row[attribute] = attributeTypes[attribute] == typeof(double)
                    ? value.GetDouble()
                    : FormatJsonValue(value);
            }

            table.Rows.Add(row);
        }

        MeasurementsGrid.Columns.Clear();
        foreach (var option in _columnOptions)
        {
            var column = new DataGridTextColumn
            {
                Header = option.Name,
                Binding = new Binding($"[{option.Name}]"),
                SortMemberPath = option.Name,
                MinWidth = FixedColumns.Contains(option.Name) ? 140 : 120,
                Width = DataGridLength.Auto,
                Visibility = option.IsVisible ? Visibility.Visible : Visibility.Collapsed
            };
            if (option.Name == "Дата измерения")
            {
                column.Binding = new Binding($"[{option.Name}]")
                {
                    StringFormat = "dd.MM.yyyy HH:mm"
                };
            }

            MeasurementsGrid.Columns.Add(column);
        }

        MeasurementsGrid.ItemsSource = table.DefaultView;
        ResultCountText.Text = $"Найдено записей: {_records.Count}";
    }

    private void SetColumnVisibility(string name, bool isVisible)
    {
        var option = _columnOptions.FirstOrDefault(item => item.Name == name);
        if (option is null)
        {
            return;
        }

        option.IsVisible = isVisible;
        var column = MeasurementsGrid.Columns.FirstOrDefault(item => Equals(item.Header, name));
        if (column is not null)
        {
            column.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ColumnsButton_Click(object sender, RoutedEventArgs e)
    {
        ColumnsPopup.IsOpen = !ColumnsPopup.IsOpen;
    }

    private static IReadOnlyList<string> GetAttributeNames(IEnumerable<MeasurementRecord> records)
    {
        var names = new SortedSet<string>(StringComparer.CurrentCulture);
        foreach (var record in records)
        {
            using var document = JsonDocument.Parse(record.AttributesJson);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!FixedColumns.Contains(property.Name, StringComparer.Ordinal))
                {
                    names.Add(property.Name);
                }
            }
        }

        return names.ToArray();
    }

    private static Type GetAttributeColumnType(string attribute, IEnumerable<MeasurementRecord> records)
    {
        var hasValue = false;
        foreach (var record in records)
        {
            using var document = JsonDocument.Parse(record.AttributesJson);
            if (!document.RootElement.TryGetProperty(attribute, out var value)
                || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                continue;
            }

            hasValue = true;
            if (value.ValueKind != JsonValueKind.Number)
            {
                return typeof(string);
            }
        }

        return hasValue ? typeof(double) : typeof(string);
    }

    private static string FormatJsonValue(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "Да",
            JsonValueKind.False => "Нет",
            JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
            _ => value.GetRawText()
        };
    }

    private sealed class ColumnOption(string name, bool isVisible)
    {
        public string Name { get; } = name;
        public bool IsVisible { get; set; } = isVisible;
    }
}
