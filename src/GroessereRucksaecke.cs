// ---------------------------------------------------------------
//  Larger backpacks
//
//  At server start enlarges the grid layout of all backpacks
//  by an adjustable factor (default: 1.5 = +50 %).
//
//  Why a separate mod:
//  SVM can do pockets, secure containers and the container cases -
//  but NOT backpacks. In the whole of SVM there is only
//  BackpackStacking and RemoveBackpacksRestrictions on backpacks, nothing on
//  size. And touching the database directly is no longer
//  possible since SPT 4.1: it is checksum-protected, a modified
//  items.json aborts the server start. Mods may change the same
//  table at runtime - that's what they are for.
//
//  No conflict with SVM: SVM doesn't touch backpacks anywhere, so the
//  load order doesn't matter.
//
//  The factor is in rucksaecke.json next to this DLL, so that it
//  can be changed without rebuilding.
// ---------------------------------------------------------------
using System.Text.Json;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Common.Models.Logging;

// “Path” also exists in the EFT models (waypoints) - set an alias.
using Pfad = System.IO.Path;

namespace GroessereRucksaecke;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.kaan.groessererucksaecke";
    public string Name { get; init; } = "Groessere Rucksaecke";
    public string Author { get; init; } = "Kaan";
    public List<string>? Contributors { get; init; } = new();
    public SemanticVersioning.Version Version { get; init; } = new(2, 0, 0);
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; } = new();
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; } = new();
    public string? Url { get; init; } = "";
    public string License { get; init; } = "MIT";
}

[Injectable(InjectionType.Singleton)]
public class RucksackVergroesserer(
    ISptLogger<RucksackVergroesserer> logger,
    TemplateTable vorlagen) : IOnLoad
{
    // Base class "Backpack" - all backpack templates hang off it.
    private const string RucksackBasis = "5448e53e4bdc2d60728b4567";

    public Task OnLoadAsync(CancellationToken abbruch)
    {
        try
        {
            var (faktor, ausnahmen, breiteBehalten) = EinstellungenLesen();
            if (faktor <= 1.0)
            {
                logger.Info($"[Groessere Rucksaecke] Factor {faktor} - nothing to do.");
                return Task.CompletedTask;
            }

            int anzahl = 0, felderAlt = 0, felderNeu = 0;

            foreach (var (id, vorlage) in vorlagen.Items)
            {
                if (vorlage.Parent != RucksackBasis) continue;
                if (ausnahmen.Contains(id.ToString())) continue;

                var gitter = vorlage.Properties?.Grids?.ToList();
                if (gitter is null || gitter.Count == 0) continue;

                var vorher = 0;
                var nachher = 0;
                foreach (var fach in gitter)
                {
                    var eig = fach.Properties;
                    // CellsH/CellsV are int? - without values the grid is
                    // nothing we could enlarge.
                    if (eig?.CellsH is not int breit || eig.CellsV is not int hoch) continue;
                    if (breit <= 0 || hoch <= 0) continue;

                    vorher += breit * hoch;
                    var (neuBreit, neuHoch) = breiteBehalten
                        ? NurHoeher(breit, hoch, faktor)
                        : Skaliere(breit, hoch, faktor);
                    eig.CellsH = neuBreit;
                    eig.CellsV = neuHoch;
                    nachher += neuBreit * neuHoch;
                }

                if (vorher == 0) continue;

                // Grids is an IEnumerable - write the list back,
                // the same way SVM does for the containers.
                vorlage.Properties!.Grids = gitter;
                anzahl++;
                felderAlt += vorher;
                felderNeu += nachher;
            }

            if (anzahl == 0)
            {
                logger.Warning("[Groessere Rucksaecke] No backpack templates found - "
                               + "has the base class changed?");
                return Task.CompletedTask;
            }

            var zuwachs = (felderNeu / (double)felderAlt - 1) * 100;
            logger.Success($"[Groessere Rucksaecke] {anzahl} backpacks: "
                           + $"{felderAlt} -> {felderNeu} slots ({zuwachs:+0.0;-0.0} %), "
                           + $"factor {faktor}" + (breiteBehalten ? ", width as in the original." : "."));
        }
        catch (Exception ex)
        {
            logger.Error("[Groessere Rucksaecke] " + ex.Message);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Looks for the grid size whose cell count comes closest to the factor.
    /// First criterion is the cell count, second the aspect ratio -
    /// that keeps the shape of the grid recognizable and a wide
    /// backpack doesn't turn into a narrow tower. Only sizes between the
    /// original size and double are searched; at factor 1.5
    /// bigger is never needed anyway.
    /// </summary>
    /// <summary>
    /// "breiteBehalten": the grid only grows downward, the width stays as in the
    /// original. Wider grids push contents off the right of the screen in the inventory.
    /// Height = cells * factor / width, rounded up, at least one row more.
    /// </summary>
    internal static (int Breit, int Hoch) NurHoeher(int breit, int hoch, double faktor)
    {
        var ziel = breit * hoch * faktor;
        var neuHoch = (int)Math.Ceiling(ziel / breit - 1e-9);
        return (breit, Math.Max(hoch + 1, neuHoch));
    }

    internal static (int Breit, int Hoch) Skaliere(int breit, int hoch, double faktor)
    {
        var ziel = (int)Math.Round(breit * hoch * faktor, MidpointRounding.AwayFromZero);
        var seite = (double)breit / hoch;

        var bestBreit = breit;
        var bestHoch = hoch;
        var bestAbstand = int.MaxValue;
        var bestSeite = double.MaxValue;

        var grenzeB = (int)Math.Ceiling(breit * Math.Max(faktor, 1.0));
        var grenzeH = (int)Math.Ceiling(hoch * Math.Max(faktor, 1.0));

        for (var nb = breit; nb <= grenzeB; nb++)
        {
            for (var nh = hoch; nh <= grenzeH; nh++)
            {
                if (nb == breit && nh == hoch) continue;
                var abstand = Math.Abs(nb * nh - ziel);
                var seitenAbstand = Math.Abs((double)nb / nh - seite);
                if (abstand < bestAbstand
                    || (abstand == bestAbstand && seitenAbstand < bestSeite))
                {
                    bestAbstand = abstand;
                    bestSeite = seitenAbstand;
                    bestBreit = nb;
                    bestHoch = nh;
                }
            }
        }

        return (bestBreit, bestHoch);
    }

    private (double Faktor, HashSet<string> Ausnahmen, bool BreiteBehalten) EinstellungenLesen()
    {
        var standard = (1.5, new HashSet<string>(), false);

        var ordner = Pfad.GetDirectoryName(typeof(RucksackVergroesserer).Assembly.Location);
        var datei = Pfad.Combine(ordner ?? ".", "rucksaecke.json");
        if (!File.Exists(datei))
        {
            logger.Info("[Groessere Rucksaecke] No rucksaecke.json - factor 1.5.");
            return standard;
        }

        try
        {
            using var papier = JsonDocument.Parse(File.ReadAllText(datei));
            var wurzel = papier.RootElement;

            var faktor = wurzel.TryGetProperty("faktor", out var f) && f.TryGetDouble(out var wert)
                ? wert
                : 1.5;

            var ausnahmen = new HashSet<string>();
            if (wurzel.TryGetProperty("ausnahmen", out var a)
                && a.ValueKind == JsonValueKind.Array)
            {
                foreach (var eintrag in a.EnumerateArray())
                {
                    var text = eintrag.GetString();
                    if (!string.IsNullOrWhiteSpace(text)) ausnahmen.Add(text);
                }
            }

            var breiteBehalten = wurzel.TryGetProperty("breiteBehalten", out var bb)
                                 && bb.ValueKind == JsonValueKind.True;

            return (faktor, ausnahmen, breiteBehalten);
        }
        catch (Exception ex)
        {
            logger.Error("[Groessere Rucksaecke] could not read rucksaecke.json ("
                         + ex.Message + ") - factor 1.5.");
            return standard;
        }
    }
}
