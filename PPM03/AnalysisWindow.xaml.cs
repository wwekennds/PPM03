using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PPM03;

public partial class AnalysisWindow : Window
{
    private static readonly string[] DefaultAttributes =
    [
        "Температура воздуха",
        "Температура дорожного полотна",
        "Относительная влажность воздуха",
        "Скорость воздушного потока",
        "Атмосферное давление",
        "Интенсивность осадков"
    ];

    private static readonly Brush[] ChartColors =
    [
        new SolidColorBrush(Color.FromRgb(128, 69, 194)),
        new SolidColorBrush(Color.FromRgb(45, 136, 205)),
        new SolidColorBrush(Color.FromRgb(230, 121, 67)),
        new SolidColorBrush(Color.FromRgb(52, 153, 111)),
        new SolidColorBrush(Color.FromRgb(210, 77, 95)),
        new SolidColorBrush(Color.FromRgb(101, 112, 194))
    ];

    private readonly string _username;
    private List<AttributeOption> _attributeOptions = [];
    private IReadOnlyList<MeasurementRecord> _records = [];

    public AnalysisWindow(string username)
    {
        InitializeComponent();
        _username = username;
        UserText.Text = $"Пользователь: {username}";
        Loaded += AnalysisWindow_Loaded;
    }

    private async void AnalysisWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            AggregationComboBox.ItemsSource = new[] { "Среднее", "Минимум", "Максимум" };
            AggregationComboBox.SelectedIndex = 0;
            IntervalComboBox.ItemsSource = new[] { "Час", "День" };
            IntervalComboBox.SelectedIndex = 0;
            NodeComboBox.ItemsSource = new[] { "Все узлы" }
                .Concat(await DatabaseService.GetNodesAsync())
                .ToArray();
            NodeComboBox.SelectedIndex = 0;
            await LoadMeasurementsAsync();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось загрузить данные для анализа: {exception.Message}",
                "Ошибка базы данных",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Close();
        }
    }

    private async void BuildChartsButton_Click(object sender, RoutedEventArgs e)
    {
        await LoadMeasurementsAsync();
    }

    private async void ResetFiltersButton_Click(object sender, RoutedEventArgs e)
    {
        NodeComboBox.SelectedIndex = 0;
        FromDatePicker.SelectedDate = null;
        ToDatePicker.SelectedDate = null;
        AggregationComboBox.SelectedIndex = 0;
        IntervalComboBox.SelectedIndex = 0;
        await LoadMeasurementsAsync();
    }

    private async Task LoadMeasurementsAsync()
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
                null,
                FromDatePicker.SelectedDate,
                ToDatePicker.SelectedDate);
            UpdateAttributeOptions();
            RenderCharts();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось построить графики: {exception.Message}",
                "Ошибка анализа",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void UpdateAttributeOptions()
    {
        var isInitialLoad = _attributeOptions.Count == 0;
        var previouslySelected = _attributeOptions
            .Where(option => option.IsSelected)
            .Select(option => option.Name)
            .ToHashSet(StringComparer.Ordinal);

        var names = GetNumericAttributeNames(_records);
        _attributeOptions = names
            .Select(name => new AttributeOption(
                name,
                isInitialLoad && DefaultAttributes.Contains(name, StringComparer.Ordinal)
                    || previouslySelected.Contains(name)))
            .ToList();

        if (isInitialLoad && _attributeOptions.All(option => !option.IsSelected))
        {
            foreach (var option in _attributeOptions.Take(4))
            {
                option.IsSelected = true;
            }
        }

        AttributesPanel.Children.Clear();
        foreach (var option in _attributeOptions)
        {
            var checkBox = new CheckBox
            {
                Content = option.Name,
                IsChecked = option.IsSelected,
                Margin = new Thickness(0, 3, 18, 3),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            checkBox.Checked += (_, _) => SetAttributeSelected(option.Name, true);
            checkBox.Unchecked += (_, _) => SetAttributeSelected(option.Name, false);
            AttributesPanel.Children.Add(checkBox);
        }
    }

    private void SetAttributeSelected(string name, bool isSelected)
    {
        var option = _attributeOptions.FirstOrDefault(item => item.Name == name);
        if (option is null)
        {
            return;
        }

        option.IsSelected = isSelected;
        RenderCharts();
    }

    private void RenderCharts()
    {
        ChartsPanel.Children.Clear();
        var selectedAttributes = _attributeOptions.Where(option => option.IsSelected).ToArray();

        if (_records.Count == 0)
        {
            ChartsPanel.Children.Add(CreateMessage("За выбранный период измерений нет."));
            ResultText.Text = "Измерений: 0";
            return;
        }

        if (selectedAttributes.Length == 0)
        {
            ChartsPanel.Children.Add(CreateMessage("Выберите хотя бы один показатель."));
            ResultText.Text = $"Измерений: {_records.Count}";
            return;
        }

        var aggregation = AggregationComboBox.SelectedItem?.ToString() ?? "Среднее";
        var isDaily = IntervalComboBox.SelectedItem?.ToString() == "День";

        for (var index = 0; index < selectedAttributes.Length; index++)
        {
            var attribute = selectedAttributes[index].Name;
            var points = AggregateAttribute(attribute, aggregation, isDaily);
            var chart = new TimeSeriesChart(
                points,
                GetUnit(attribute),
                ChartColors[index % ChartColors.Length],
                isDaily)
            {
                Height = 250,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            var cardContent = new StackPanel();
            cardContent.Children.Add(new TextBlock
            {
                Text = $"{attribute} ({GetUnit(attribute)})",
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(69, 58, 81)),
                Margin = new Thickness(4, 0, 4, 8)
            });
            cardContent.Children.Add(chart);

            ChartsPanel.Children.Add(new Border
            {
                Padding = new Thickness(16, 14, 16, 10),
                Margin = new Thickness(0, 0, 0, 14),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 220, 233)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = cardContent
            });
        }

        var interval = isDaily ? "по дням" : "по часам";
        ResultText.Text = $"Измерений: {_records.Count} · Показателей: {selectedAttributes.Length} · {aggregation}, {interval}";
    }

    private IReadOnlyList<ChartDataPoint> AggregateAttribute(
        string attribute,
        string aggregation,
        bool isDaily)
    {
        var buckets = new SortedDictionary<DateTimeOffset, List<double>>();
        foreach (var record in _records)
        {
            using var document = JsonDocument.Parse(record.AttributesJson);
            if (!document.RootElement.TryGetProperty(attribute, out var value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetDouble(out var number))
            {
                continue;
            }

            var timestamp = GetBucketTimestamp(record.MeasuredAt, isDaily);
            if (!buckets.TryGetValue(timestamp, out var values))
            {
                values = [];
                buckets.Add(timestamp, values);
            }

            values.Add(number);
        }

        return buckets.Select(bucket => new ChartDataPoint(
                bucket.Key,
                aggregation switch
                {
                    "Минимум" => bucket.Value.Min(),
                    "Максимум" => bucket.Value.Max(),
                    _ => bucket.Value.Average()
                }))
            .ToArray();
    }

    private static DateTimeOffset GetBucketTimestamp(DateTimeOffset timestamp, bool isDaily)
    {
        return isDaily
            ? new DateTimeOffset(timestamp.Year, timestamp.Month, timestamp.Day, 0, 0, 0, timestamp.Offset)
            : new DateTimeOffset(timestamp.Year, timestamp.Month, timestamp.Day, timestamp.Hour, 0, 0, timestamp.Offset);
    }

    private static IReadOnlyList<string> GetNumericAttributeNames(IEnumerable<MeasurementRecord> records)
    {
        var names = new SortedSet<string>(StringComparer.CurrentCulture);
        foreach (var record in records)
        {
            using var document = JsonDocument.Parse(record.AttributesJson);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Number)
                {
                    names.Add(property.Name);
                }
            }
        }

        return names.ToArray();
    }

    private static string GetUnit(string attribute)
    {
        return attribute switch
        {
            "Температура воздуха" or "Температура точки росы" or "Температура дорожного полотна" => "°C",
            "Относительная влажность воздуха" => "%",
            "Скорость воздушного потока" => "м/с",
            "Направление воздушного потока" => "°",
            "Атмосферное давление" => "гПа",
            "Интенсивность осадков" => "мм/ч",
            "Накопленные осадки" => "мм",
            "Метеорологическая оптическая дальность" => "м",
            "Концентрация CO2" => "ppm",
            "Толщина водной пленки" or "Толщина льда" => "мм",
            "Толщина снежного покрова" => "см",
            "Коэффициент сцепления" => "—",
            _ => "ед."
        };
    }

    private void OpenArchiveButton_Click(object sender, RoutedEventArgs e)
    {
        var archiveWindow = new ArchiveWindow(_username);
        Application.Current.MainWindow = archiveWindow;
        archiveWindow.Show();
        Close();
    }

    private static TextBlock CreateMessage(string text)
    {
        return new TextBlock
        {
            Text = text,
            Margin = new Thickness(4, 20, 4, 20),
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.FromRgb(113, 107, 121)),
            TextAlignment = TextAlignment.Center
        };
    }

    private sealed class AttributeOption(string name, bool isSelected)
    {
        public string Name { get; } = name;
        public bool IsSelected { get; set; } = isSelected;
    }
}
