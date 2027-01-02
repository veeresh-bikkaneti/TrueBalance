using System.Text.Json;
using System.Text.Json.Nodes;
using Application.Papers;
using Domain.Entities;
using Domain.Enums;

namespace Infrastructure.Data;

/// <summary>
/// The old CSV profiles now live in PaperTemplates (kind "statement", format Csv):
/// the field map holds each statement field's header name, the options JSON holds
/// the rest of the profile. The import flow still speaks CsvMappingProfile, so this
/// adapter converts both ways. The profile migration in the paper-templates
/// migration wrote the same JSON shape.
/// </summary>
public static class CsvProfileTemplates
{
    public const string StatementKindId = "statement";

    public static CsvMappingProfile ToProfile(PaperTemplate template)
    {
        var map = FieldMapEntry.ParseFieldMap(template.FieldMapJson);
        string? Header(string field) => map.TryGetValue(field, out var entry) ? entry?.Header : null;
        var options = PaperOptions.Parse(template.OptionsJson);
        return new CsvMappingProfile
        {
            Id = template.Id,
            BankName = template.Name,
            DateColumn = Header("date") ?? string.Empty,
            DescriptionColumn = Header("description") ?? string.Empty,
            AmountColumn = Header("amount"),
            DebitColumn = Header("debit"),
            CreditColumn = Header("credit"),
            BalanceColumn = Header("balance"),
            DateFormat = options.DateStyle,
            AmountLayout = options.Layout,
            DebitsCarryMinus = options.DebitsCarryMinus,
            IndicatorColumn = ReadString(template.OptionsJson, "indicatorColumn"),
            MoneyInMarker = options.MoneyInMarker,
            MoneyOutMarker = options.MoneyOutMarker,
            BalanceMeaning = options.Meaning,
            LayoutConfirmed = template.LayoutConfirmed,
            Format = template.Format
        };
    }

    public static void ApplyToTemplate(CsvMappingProfile profile, PaperTemplate template)
    {
        var map = new Dictionary<string, FieldMapEntry?>
        {
            ["date"] = new FieldMapEntry(Header: profile.DateColumn),
            ["description"] = new FieldMapEntry(Header: profile.DescriptionColumn),
            ["amount"] = profile.AmountColumn is null ? null : new FieldMapEntry(Header: profile.AmountColumn),
            ["debit"] = profile.DebitColumn is null ? null : new FieldMapEntry(Header: profile.DebitColumn),
            ["credit"] = profile.CreditColumn is null ? null : new FieldMapEntry(Header: profile.CreditColumn),
            ["balance"] = profile.BalanceColumn is null ? null : new FieldMapEntry(Header: profile.BalanceColumn)
        };
        template.Name = profile.BankName;
        template.FieldMapJson = FieldMapEntry.ToJson(map);
        var options = new JsonObject
        {
            ["amountLayout"] = profile.AmountLayout.ToString(),
            ["debitsCarryMinus"] = profile.DebitsCarryMinus,
            ["balanceMeaning"] = profile.BalanceMeaning.ToString()
        };
        if (profile.DateFormat is not null) options["dateStyle"] = profile.DateFormat;
        if (profile.IndicatorColumn is not null) options["indicatorColumn"] = profile.IndicatorColumn;
        if (profile.MoneyInMarker is not null) options["moneyInMarker"] = profile.MoneyInMarker;
        if (profile.MoneyOutMarker is not null) options["moneyOutMarker"] = profile.MoneyOutMarker;
        template.OptionsJson = options.ToJsonString();
        template.LayoutConfirmed = profile.LayoutConfirmed;
    }

    private static string? ReadString(string json, string property)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty(property, out var el) && el.ValueKind == JsonValueKind.String
                ? el.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
