using EPiljara.Domain.Common;
using EPiljara.Domain.Enums;

namespace EPiljara.Domain.Entities;

/// <summary>
/// Roba koja je ostala poslije završenih dostava jedne sedmice. Robu ne skladištimo — svake
/// sedmice se nabavlja svježe — pa ostatak važi samo za SLJEDEĆU sedmicu: njena nabavka
/// (otkupni listovi) kupuje naručeno minus ovo. Ono što se ni tada ne potroši, novi upis pokaže.
/// </summary>
public class OstatakRobe : Entity
{
    /// <summary>Isporučena sedmica poslije koje je roba ostala.</summary>
    public int Godina { get; set; }
    public int Sedmica { get; set; }
    public Guid ProductId { get; set; }
    /// <summary>Naziv u trenutku upisa — red ostaje čitljiv i kad se artikal kasnije preimenuje.</summary>
    public string Naziv { get; set; } = string.Empty;
    public Unit Jedinica { get; set; } = Unit.Kom;
    /// <summary>Koliko je ostalo (≥ 0). Nula je upis „ništa nije ostalo", ne izostanak upisa.</summary>
    public decimal Kolicina { get; set; }
    public DateTime UpisanoAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Dio ostatka koji nije za dalju distribuciju (0..Kolicina). Nabavka sljedeće sedmice računa
    /// samo <see cref="Upotrebljivo"/>, pa otpisano kupuje ponovo.
    /// </summary>
    public decimal Otpisano { get; set; }

    /// <summary>Kad je neko pregledao robu (uredna ili otpisana). Null = još nije provjereno.</summary>
    public DateTime? ProvjerenoAt { get; set; }

    public decimal Upotrebljivo => Math.Max(0m, Kolicina - Otpisano);
}
