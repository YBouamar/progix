using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Progix.SharedKernel;

/// <summary>Date reçue avec une année impossible : la requête est refusée avec ce message.</summary>
public sealed class DateImplausibleException(string message) : Exception(message);

/// <summary>
/// Dates reçues par l'API (2026-12-24) : année de 1900 à 2100, les mêmes bornes que le champ de date de l'écran. Une année en cours de frappe
/// (0002, 0020, 20261) n'entre jamais en base. Les dates déjà enregistrées se lisent et s'envoient telles quelles.
/// </summary>
public sealed class DatePlausible : JsonConverter<DateOnly>
{
    public static readonly DateOnly Min = new(1900, 1, 1);
    public static readonly DateOnly Max = new(2100, 12, 31);

    public override DateOnly Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var texte = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        if (DateOnly.TryParseExact(texte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d >= Min && d <= Max) return d;
        throw new DateImplausibleException($"Date incomplète ou impossible : l'année s'écrit sur quatre chiffres, de {Min.Year} à {Max.Year}.");
    }

    public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
}

public static class DatesPlausibles
{
    /// <summary>Répond 400 avec le message, au lieu d'une erreur du serveur.</summary>
    public static IApplicationBuilder UseDatesPlausibles(this IApplicationBuilder app) => app.Use(async (http, suite) =>
    {
        try { await suite(http); }
        catch (DateImplausibleException ex) when (!http.Response.HasStarted)
        {
            http.Response.StatusCode = StatusCodes.Status400BadRequest;
            await http.Response.WriteAsJsonAsync(new { message = ex.Message });
        }
    });
}
