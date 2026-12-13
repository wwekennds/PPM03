using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace PPM03;

internal sealed record AppUser(string Username);

internal sealed record MeasurementRecord(
    int Id,
    string Node,
    string EquipmentSubtype,
    DateTimeOffset MeasuredAt,
    string AttributesJson);

internal static class DatabaseService
{
    private const string SeedUsername = "admin";
    private const string SeedPassword = "admin";
    private const int PasswordIterations = 120_000;

    private static readonly string ConnectionString = LoadConnectionString();

    public static async Task InitializeAsync()
    {
        await using var context = CreateDbContext();
        await context.Database.EnsureCreatedAsync();
        await EnsureSeedUserAsync(context);
        await ImportExampleDataIfEmptyAsync(context);
    }

    public static async Task<AppUser?> AuthenticateAsync(string username, string password)
    {
        await using var context = CreateDbContext();
        var user = await context.Users.SingleOrDefaultAsync(candidate => candidate.Username == username);
        if (user is null)
        {
            return null;
        }

        var actualHash = HashPassword(password, user.PasswordSalt);
        if (!CryptographicOperations.FixedTimeEquals(user.PasswordHash, actualHash))
        {
            return null;
        }

        user.LastLogin = DateTime.UtcNow;
        await context.SaveChangesAsync();
        return new AppUser(user.Username);
    }

    public static async Task<IReadOnlyList<string>> GetNodesAsync()
    {
        await using var context = CreateDbContext();
        return await context.Measurements
            .AsNoTracking()
            .Select(measurement => measurement.Node)
            .Distinct()
            .OrderBy(node => node)
            .ToListAsync();
    }

    public static async Task<IReadOnlyList<string>> GetEquipmentSubtypesAsync()
    {
        await using var context = CreateDbContext();
        return await context.Measurements
            .AsNoTracking()
            .Select(measurement => measurement.EquipmentSubtype)
            .Distinct()
            .OrderBy(subtype => subtype)
            .ToListAsync();
    }

    public static async Task<IReadOnlyList<MeasurementRecord>> GetMeasurementsAsync(
        string? node,
        string? equipmentSubtype,
        DateTime? fromDate,
        DateTime? toDate)
    {
        await using var context = CreateDbContext();
        IQueryable<MeasurementEntity> query = context.Measurements.AsNoTracking();

        if (node is not null)
        {
            query = query.Where(measurement => measurement.Node == node);
        }

        if (equipmentSubtype is not null)
        {
            query = query.Where(measurement => measurement.EquipmentSubtype == equipmentSubtype);
        }

        if (fromDate is DateTime startDate)
        {
            var start = startDate.Date;
            query = query.Where(measurement => measurement.MeasuredAt.Date >= start);
        }

        if (toDate is DateTime endDate)
        {
            var end = endDate.Date;
            query = query.Where(measurement => measurement.MeasuredAt.Date <= end);
        }

        return await query
            .OrderByDescending(measurement => measurement.MeasuredAt)
            .ThenByDescending(measurement => measurement.Id)
            .Select(measurement => new MeasurementRecord(
                measurement.Id,
                measurement.Node,
                measurement.EquipmentSubtype,
                measurement.MeasuredAt,
                measurement.AttributesJson))
            .ToListAsync();
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        return new AppDbContext(options);
    }

    private static async Task EnsureSeedUserAsync(AppDbContext context)
    {
        if (await context.Users.AnyAsync(user => user.Username == SeedUsername))
        {
            return;
        }

        var salt = RandomNumberGenerator.GetBytes(16);
        context.Users.Add(new UserEntity
        {
            Username = SeedUsername,
            PasswordSalt = salt,
            PasswordHash = HashPassword(SeedPassword, salt)
        });
        await context.SaveChangesAsync();
    }

    private static async Task ImportExampleDataIfEmptyAsync(AppDbContext context)
    {
        if (await context.Measurements.AnyAsync())
        {
            return;
        }

        var dataDirectory = Path.Combine(AppContext.BaseDirectory, "instructions", "example_data");
        if (!Directory.Exists(dataDirectory))
        {
            throw new DirectoryNotFoundException($"Не найдена папка с примерами данных: {dataDirectory}");
        }

        var files = Directory.GetFiles(dataDirectory, "*.json")
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (files.Length == 0)
        {
            throw new FileNotFoundException($"В папке {dataDirectory} нет JSON-файлов измерений.");
        }

        var measurements = new List<MeasurementEntity>(files.Length);
        foreach (var file in files)
        {
            var json = await File.ReadAllTextAsync(file);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var node = GetRequiredString(root, "Узел", file);
            var subtype = GetRequiredString(root, "Подтип оборудования", file);
            var measuredAtText = GetRequiredString(root, "Дата измерения", file);
            if (!DateTimeOffset.TryParse(
                    measuredAtText,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var measuredAt))
            {
                throw new InvalidDataException(
                    $"Некорректная дата измерения в файле {Path.GetFileName(file)}: {measuredAtText}");
            }

            measurements.Add(new MeasurementEntity
            {
                Node = node,
                EquipmentSubtype = subtype,
                MeasuredAt = measuredAt,
                AttributesJson = json,
                SourceFile = Path.GetFileName(file)
            });
        }

        context.Measurements.AddRange(measurements);
        await context.SaveChangesAsync();
    }

    private static string GetRequiredString(JsonElement root, string propertyName, string file)
    {
        if (!root.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException(
                $"В файле {Path.GetFileName(file)} отсутствует текстовое поле «{propertyName}».");
        }

        return value.GetString()!;
    }

    private static byte[] HashPassword(string password, byte[] salt)
    {
        return Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            PasswordIterations,
            HashAlgorithmName.SHA256,
            32);
    }

    private static string LoadConnectionString()
    {
        var environmentValue = Environment.GetEnvironmentVariable("PPM03_CONNECTION_STRING");
        if (!string.IsNullOrWhiteSpace(environmentValue))
        {
            return environmentValue;
        }

        var settingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        using var settings = JsonDocument.Parse(File.ReadAllText(settingsPath));
        return settings.RootElement
            .GetProperty("ConnectionStrings")
            .GetProperty("DefaultConnection")
            .GetString()
            ?? throw new InvalidDataException("В appsettings.json не задан DefaultConnection.");
    }
}
