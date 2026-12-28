// Quiz musical — petit serveur local pour IIS (ou dotnet run).
// État de partie en mémoire seulement : aucune base de données, rien ne sort
// du réseau local. Redémarrer l'app repart une partie neuve.

var builder = WebApplication.CreateBuilder(args);

// En autonome (hors IIS), on peut forcer l'écoute sur le réseau local :
//   set QUIZ_URLS=http://0.0.0.0:8080
var urls = Environment.GetEnvironmentVariable("QUIZ_URLS");
if (!string.IsNullOrWhiteSpace(urls))
    builder.WebHost.UseUrls(urls);

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

var partie = new Partie();

// État complet, interrogé par les téléphones aux ~2 secondes.
// ?joueur=<id> sert aussi de battement de présence.
app.MapGet("/api/etat", (string? joueur) => Results.Json(partie.Etat(joueur)));

// Rejoindre (ou retrouver) un joueur par son prénom.
app.MapPost("/api/joueurs", (RejoindreRequete req) =>
{
    var nom = (req.Nom ?? "").Trim();
    if (nom.Length is 0 or > 24)
        return Results.BadRequest(new { erreur = "Prénom de 1 à 24 caractères." });
    return Results.Json(partie.Rejoindre(nom));
});

// Mettre ou enlever un X sur sa propre carte.
app.MapPost("/api/joueurs/{id}/marque", (string id, MarqueRequete req) =>
    partie.Marquer(id, req.Index, req.Valeur) is { } j
        ? Results.Json(j)
        : Results.NotFound());

// Bonus face A : effacer un X sur la carte d'un adversaire.
app.MapPost("/api/joueurs/{id}/effacer-x", (string id, EffacerRequete req) =>
    partie.EffacerX(id, req.Index) is { } j
        ? Results.Json(j)
        : Results.NotFound());

// Nouvelle carte pour ce joueur (X effacés).
app.MapPost("/api/joueurs/{id}/nouvelle-carte", (string id) =>
    partie.NouvelleCarte(id) is { } j
        ? Results.Json(j)
        : Results.NotFound());

// Quitter la partie.
app.MapDelete("/api/joueurs/{id}", (string id) =>
    partie.Quitter(id) ? Results.NoContent() : Results.NotFound());

// Lancer le dé : le serveur tire, tout le monde voit le résultat via /api/etat.
app.MapPost("/api/de/lancer", (LancerRequete req) =>
{
    var face = req.Face == "B" ? "B" : "A";
    return Results.Json(partie.LancerDe(req.JoueurId, face));
});

// Repartir à neuf pour tout le monde.
app.MapPost("/api/reinitialiser", () =>
{
    partie.Reinitialiser();
    return Results.NoContent();
});

app.Run();

record RejoindreRequete(string? Nom);
record MarqueRequete(int Index, bool Valeur);
record EffacerRequete(int Index);
record LancerRequete(string? JoueurId, string? Face);

class Joueur
{
    public required string Id { get; init; }
    public required string Nom { get; set; }
    public required string[] Cases { get; set; }
    public required bool[] Marques { get; set; }
    public DateTimeOffset VuLe { get; set; } = DateTimeOffset.UtcNow;
}

record DeResultat(int Numero, string Face, int Index, string Couleur, string? ParQui, DateTimeOffset Quand);

class Partie
{
    public static readonly string[] Couleurs = ["mauve", "bleu", "rose", "vert", "jaune"];
    public const int Centre = 12;

    // Les 12 lignes gagnantes : 5 rangées, 5 colonnes, 2 diagonales.
    public static readonly int[][] Lignes = ConstruireLignes();

    readonly object _verrou = new();
    readonly Dictionary<string, Joueur> _joueurs = new();
    DeResultat? _de;
    int _numeroDe;

    static int[][] ConstruireLignes()
    {
        var lignes = new List<int[]>();
        for (var r = 0; r < 5; r++) lignes.Add([.. Enumerable.Range(0, 5).Select(c => r * 5 + c)]);
        for (var c = 0; c < 5; c++) lignes.Add([.. Enumerable.Range(0, 5).Select(r => r * 5 + c)]);
        lignes.Add([0, 6, 12, 18, 24]);
        lignes.Add([4, 8, 12, 16, 20]);
        return [.. lignes];
    }

    public object Etat(string? joueurId)
    {
        lock (_verrou)
        {
            if (joueurId is not null && _joueurs.TryGetValue(joueurId, out var moi))
                moi.VuLe = DateTimeOffset.UtcNow;

            return new
            {
                joueurs = _joueurs.Values
                    .OrderBy(j => j.Nom, StringComparer.CurrentCultureIgnoreCase)
                    .Select(Vue)
                    .ToArray(),
                de = _de,
            };
        }
    }

    public object Rejoindre(string nom)
    {
        lock (_verrou)
        {
            // Même prénom = même joueur : recharger la page retrouve sa carte.
            var existant = _joueurs.Values.FirstOrDefault(j =>
                string.Equals(j.Nom, nom, StringComparison.CurrentCultureIgnoreCase));
            if (existant is not null)
            {
                existant.VuLe = DateTimeOffset.UtcNow;
                return Vue(existant);
            }

            var joueur = new Joueur
            {
                Id = Guid.NewGuid().ToString("N"),
                Nom = nom,
                Cases = GenererCarte(),
                Marques = new bool[25],
            };
            _joueurs[joueur.Id] = joueur;
            return Vue(joueur);
        }
    }

    public object? Marquer(string id, int index, bool valeur)
    {
        lock (_verrou)
        {
            if (!_joueurs.TryGetValue(id, out var j) || index is < 0 or >= 25 || index == Centre)
                return null;
            j.Marques[index] = valeur;
            j.VuLe = DateTimeOffset.UtcNow;
            return Vue(j);
        }
    }

    public object? EffacerX(string id, int index)
    {
        lock (_verrou)
        {
            if (!_joueurs.TryGetValue(id, out var j) || index is < 0 or >= 25 || index == Centre)
                return null;
            j.Marques[index] = false;
            return Vue(j);
        }
    }

    public object? NouvelleCarte(string id)
    {
        lock (_verrou)
        {
            if (!_joueurs.TryGetValue(id, out var j)) return null;
            j.Cases = GenererCarte();
            j.Marques = new bool[25];
            j.VuLe = DateTimeOffset.UtcNow;
            return Vue(j);
        }
    }

    public bool Quitter(string id)
    {
        lock (_verrou) return _joueurs.Remove(id);
    }

    public DeResultat LancerDe(string? joueurId, string face)
    {
        lock (_verrou)
        {
            var index = Random.Shared.Next(6); // 5 couleurs + Joker
            string? parQui = null;
            if (joueurId is not null && _joueurs.TryGetValue(joueurId, out var j))
            {
                parQui = j.Nom;
                j.VuLe = DateTimeOffset.UtcNow;
            }
            _de = new DeResultat(
                ++_numeroDe, face, index,
                index < Couleurs.Length ? Couleurs[index] : "joker",
                parQui, DateTimeOffset.UtcNow);
            return _de;
        }
    }

    public void Reinitialiser()
    {
        lock (_verrou)
        {
            _joueurs.Clear();
            _de = null;
            _numeroDe = 0;
        }
    }

    static object Vue(Joueur j)
    {
        var x = j.Marques.Count(m => m);
        // Progression par ligne, centre libre compté comme marqué.
        var progressions = Lignes
            .Select(l => l.Count(i => i == Centre || j.Marques[i]))
            .ToArray();
        return new
        {
            id = j.Id,
            nom = j.Nom,
            cases = j.Cases,
            marques = j.Marques,
            x,
            lignes = progressions.Count(p => p == 5),
            meilleur = progressions.Max(),
            actif = DateTimeOffset.UtcNow - j.VuLe < TimeSpan.FromSeconds(30),
        };
    }

    // 24 cases : 5 couleurs équilibrées (5,5,5,5,4), la couleur à 4 tirée au
    // hasard, aucune case voisine de même couleur. Même logique que la carte
    // partageable cartes-quiz.
    public static string[] GenererCarte()
    {
        string[]? meilleur = null;
        var meilleurScore = int.MaxValue;

        for (var essai = 0; essai < 200; essai++)
        {
            var restant = new Dictionary<string, int>();
            var aQuatre = Random.Shared.Next(Couleurs.Length);
            for (var i = 0; i < Couleurs.Length; i++)
                restant[Couleurs[i]] = i == aQuatre ? 4 : 5;

            var cases = new string?[25];
            cases[Centre] = "centre";
            var bloque = false;

            for (var i = 0; i < 25 && !bloque; i++)
            {
                if (i == Centre) continue;
                var r = i / 5;
                var c = i % 5;
                var interdites = new HashSet<string?>();
                if (c > 0) interdites.Add(cases[i - 1]);
                if (r > 0) interdites.Add(cases[i - 5]);

                var candidats = Couleurs
                    .Where(coul => restant[coul] > 0 && !interdites.Contains(coul))
                    .ToArray();
                if (candidats.Length == 0) { bloque = true; break; }

                // Tirage pondéré par le nombre restant, pour garder l'équilibre.
                var total = candidats.Sum(coul => restant[coul]);
                var tirage = Random.Shared.Next(total);
                var choisi = candidats[^1];
                foreach (var coul in candidats)
                {
                    tirage -= restant[coul];
                    if (tirage < 0) { choisi = coul; break; }
                }
                cases[i] = choisi;
                restant[choisi]--;
            }

            if (bloque) continue;
            var complet = cases.Select(c => c!).ToArray();
            var score = Adjacences(complet);
            if (score < meilleurScore) { meilleur = complet; meilleurScore = score; }
            if (score == 0) break;
        }

        return meilleur!;
    }

    static int Adjacences(string[] cases)
    {
        var n = 0;
        for (var i = 0; i < 25; i++)
        {
            if (i == Centre) continue;
            var r = i / 5;
            var c = i % 5;
            if (c < 4 && i + 1 != Centre && cases[i] == cases[i + 1]) n++;
            if (r < 4 && i + 5 != Centre && cases[i] == cases[i + 5]) n++;
        }
        return n;
    }
}
