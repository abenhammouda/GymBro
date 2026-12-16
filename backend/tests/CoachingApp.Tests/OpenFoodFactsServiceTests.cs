using System.Net;
using CoachingApp.Infrastructure.Services;

namespace CoachingApp.Tests;

/// <summary>B-005 : le service Open Food Facts seul (requête envoyée, sélection du produit, pannes, limiteur).</summary>
public class OpenFoodFactsServiceTests
{
    private static async Task<(OpenFoodFactsService.OffFood? Food, int Calls)> Find(
        string query, params Dictionary<string, object?>[] products)
    {
        var handler = OffFake.Returning(OffFake.Json(products));
        var food = await OffFake.Service(handler).FindAsync(query);
        return (food, handler.CallCount);
    }

    // ---------- 4. Sélection du produit ----------

    [Fact]
    public async Task Nom_exact_est_accepte_et_les_macros_sont_arrondies_a_2_decimales()
    {
        var (food, calls) = await Find("riz basmati",
            OffFake.Product("Riz basmati", kcal: 350, prot: 8.456, carb: 77.004, fat: 1));

        Assert.Equal(1, calls);
        Assert.NotNull(food);
        Assert.Equal("Riz basmati", food!.Name);
        Assert.Null(food.NameFr);
        Assert.Equal(350m, food.KcalPer100g);
        Assert.Equal(8.46m, food.ProteinsPer100g);
        Assert.Equal(77m, food.CarbsPer100g);
        Assert.Equal(1m, food.FatsPer100g);
    }

    [Fact]
    public async Task Le_nom_francais_est_prefere_pour_l_affichage_et_chaque_nom_peut_servir_a_la_correspondance()
    {
        var (food, _) = await Find("riz basmati",
            OffFake.Product("Basmati rice", nameFr: "Riz basmati"));

        Assert.NotNull(food);
        Assert.Equal("Riz basmati", food!.Name);
        Assert.Equal("Riz basmati", food.NameFr);
    }

    [Fact]
    public async Task Nom_trop_different_est_refuse()
    {
        var (food, calls) = await Find("riz basmati", OffFake.Product("Chocolat noir 70%"));

        Assert.Equal(1, calls);
        Assert.Null(food);
    }

    [Fact]
    public async Task Nom_d_un_seul_mot_avec_un_mot_en_plus_est_refuse()
    {
        // « riz » contre « riz basmati » : Jaccard 1/2 = 0,5 < 0,65
        var (food, _) = await Find("riz", OffFake.Product("Riz basmati"));
        Assert.Null(food);
    }

    [Theory]
    [InlineData("riz basmati", "Riz basmati bio")]
    [InlineData("skyr nature", "Skyr nature vanille")]
    [InlineData("jambon blanc", "Jambon blanc fumé")]
    public async Task Mot_en_plus_cote_produit_est_refuse(string query, string product)
    {
        var (food, calls) = await Find(query, OffFake.Product(product));
        Assert.Equal(1, calls);
        Assert.Null(food);
    }

    [Theory]
    [InlineData("riz basmati", "Riz")]
    [InlineData("skyr nature vanille", "Skyr nature")]
    [InlineData("jambon blanc fumé", "Jambon blanc")]
    public async Task Mot_manquant_cote_produit_est_refuse(string query, string product)
    {
        var (food, _) = await Find(query, OffFake.Product(product));
        Assert.Null(food);
    }

    [Fact]
    public async Task Memes_mots_dans_un_autre_ordre_sont_acceptes()
    {
        var (food, _) = await Find("basmati riz", OffFake.Product("Riz basmati"));
        Assert.NotNull(food);
    }

    [Theory]
    [InlineData("flocons d'avoine", "Flocons avoine")]
    [InlineData("flocons avoine", "Flocons d'avoine")]
    [InlineData("purée de pommes", "Purée pommes")]
    [InlineData("Purée pommes", "Purée de pommes")]
    [InlineData("pâtes à la tomate", "Pates tomate")]
    [InlineData("riz and beans", "Riz beans")]
    public async Task Mots_vides_sont_ignores_des_deux_cotes(string query, string product)
    {
        var (food, _) = await Find(query, OffFake.Product(product));
        Assert.NotNull(food);
    }

    [Fact]
    public async Task Le_mot_sans_n_est_pas_un_mot_vide_il_fait_une_difference()
    {
        var (a, _) = await Find("yaourt sans sucre", OffFake.Product("Yaourt sucre"));
        var (b, _) = await Find("yaourt sucre", OffFake.Product("Yaourt sans sucre"));
        var (c, _) = await Find("yaourt sans sucre", OffFake.Product("Yaourt sans sucre"));
        Assert.Null(a);
        Assert.Null(b);
        Assert.NotNull(c);
    }

    [Theory]
    [InlineData("Riz, basmati")]
    [InlineData("Riz - basmati !")]
    [InlineData("(Riz) basmati")]
    [InlineData("Riz/basmati")]
    [InlineData("Riz’basmati")]
    [InlineData("Riz_basmati")]
    public async Task Ponctuation_et_apostrophes_du_nom_produit_ne_gênent_pas(string product)
    {
        var (food, _) = await Find("riz basmati", OffFake.Product(product));
        Assert.NotNull(food);
    }

    [Fact]
    public async Task Apostrophe_collee_dans_le_nom_cherche_et_le_nom_produit()
    {
        var (food, _) = await Find("lait d'amande", OffFake.Product("Lait d’amande"));
        Assert.NotNull(food);
    }

    [Fact]
    public async Task Un_nom_fr_egal_suffit_meme_si_le_nom_anglais_differe_et_inversement()
    {
        var (a, _) = await Find("riz basmati", OffFake.Product("Basmati rice", nameFr: "Riz basmati"));
        var (b, _) = await Find("riz basmati", OffFake.Product("Riz basmati", nameFr: "Basmati rice bio"));
        Assert.NotNull(a);
        Assert.NotNull(b);
    }

    [Theory]
    [InlineData("kcal")]
    [InlineData("prot")]
    [InlineData("carb")]
    [InlineData("fat")]
    public async Task Macro_manquante_est_refusee(string missing)
    {
        var p = OffFake.Product("Riz basmati",
            omitKcal: missing == "kcal", omitProt: missing == "prot",
            omitCarb: missing == "carb", omitFat: missing == "fat");

        var (food, _) = await Find("riz basmati", p);

        Assert.Null(food);
    }

    [Fact]
    public async Task Macro_non_numerique_ou_nulle_est_traitee_comme_absente()
    {
        var (a, _) = await Find("riz basmati", OffFake.Product("Riz basmati", prot: "n/a"));
        var (b, _) = await Find("riz basmati", OffFake.Product("Riz basmati", carb: null, omitCarb: true));
        Assert.Null(a);
        Assert.Null(b);
    }

    [Fact]
    public async Task Valeur_negative_est_refusee()
    {
        // kcal 350 = 4*(-1) + 4*88.25 + 9*0.. : la cohérence serait vérifiée si la borne basse ne l'arrêtait pas avant
        var (food, _) = await Find("riz basmati", OffFake.Product("Riz basmati", kcal: 350, prot: -1, carb: 90, fat: 1));
        Assert.Null(food);
    }

    [Fact]
    public async Task Macro_superieure_a_100_g_est_refusee_et_100_g_pile_est_accepte()
    {
        var (over, _) = await Find("sucre", OffFake.Product("Sucre", kcal: 404, prot: 0, carb: 101, fat: 0));
        var (exact, _) = await Find("sucre", OffFake.Product("Sucre", kcal: 400, prot: 0, carb: 100, fat: 0));
        Assert.Null(over);
        Assert.NotNull(exact);
    }

    [Fact]
    public async Task Kcal_superieur_a_900_est_refuse_meme_si_les_macros_sont_coherentes()
    {
        // 100 g de lipides = 900 kcal ; 901 est cohérent (écart 1) et P+G+L = 100 : seule la borne 900 refuse
        var (food, _) = await Find("huile", OffFake.Product("Huile", kcal: 901, prot: 0, carb: 0, fat: 100));
        Assert.Null(food);
    }

    [Fact]
    public async Task Huile_pure_a_900_kcal_est_acceptee()
    {
        var (food, _) = await Find("huile", OffFake.Product("Huile", kcal: 900, prot: 0, carb: 0, fat: 100));
        Assert.NotNull(food);
    }

    [Fact]
    public async Task Kcal_incoherent_avec_4P_4G_9L_est_refuse()
    {
        // attendu 4*1 + 4*1 + 9*1 = 17, annoncé 500
        var (food, _) = await Find("riz basmati", OffFake.Product("Riz basmati", kcal: 500, prot: 1, carb: 1, fat: 1));
        Assert.Null(food);
    }

    [Fact]
    public async Task Coherence_kcal_borne_a_25_pourcent()
    {
        // attendu 4*75 = 300 ; 400 kcal : écart 100 = 25 % de 400 → accepté ; 404 : écart 104 > 101 → refusé
        var (atLimit, _) = await Find("riz basmati", OffFake.Product("Riz basmati", kcal: 400, prot: 0, carb: 75, fat: 0));
        var (over, _) = await Find("riz basmati", OffFake.Product("Riz basmati", kcal: 404, prot: 0, carb: 75, fat: 0));
        Assert.NotNull(atLimit);
        Assert.Null(over);
    }

    [Fact]
    public async Task Faibles_calories_la_coherence_est_toujours_verifiee_avec_une_tolerance_de_10_kcal()
    {
        // 0 kcal annoncé mais 30 g de protéines (120 kcal attendues) : refusé
        var (zeroWithProtein, _) = await Find("eau", OffFake.Product("Eau", kcal: 0, prot: 30, carb: 0, fat: 0));
        // 5 kcal avec 1 g de glucides (4 attendues) : écart 1 <= 10 : accepté
        var (low, _) = await Find("eau", OffFake.Product("Eau", kcal: 5, prot: 0, carb: 1, fat: 0));
        // 15 kcal annoncés, 0 attendu : écart 15 > max(3,75 ; 10) : refusé (l'ancien code l'acceptait)
        var (fifteen, _) = await Find("eau", OffFake.Product("Eau", kcal: 15, prot: 0, carb: 0, fat: 0));
        // tolérance exacte : écart 10 accepté, 11 refusé
        var (ten, _) = await Find("eau", OffFake.Product("Eau", kcal: 10, prot: 0, carb: 0, fat: 0));
        var (eleven, _) = await Find("eau", OffFake.Product("Eau", kcal: 11, prot: 0, carb: 0, fat: 0));
        // tout à zéro : accepté
        var (zero, _) = await Find("eau", OffFake.Product("Eau", kcal: 0, prot: 0, carb: 0, fat: 0));

        Assert.Null(zeroWithProtein);
        Assert.NotNull(low);
        Assert.Equal(5m, low!.KcalPer100g);
        Assert.Null(fifteen);
        Assert.NotNull(ten);
        Assert.Null(eleven);
        Assert.NotNull(zero);
    }

    [Fact]
    public async Task Somme_P_G_L_superieure_a_100_est_refusee_la_borne_exacte_a_100_est_acceptee()
    {
        // 60 + 60 + 0 = 120 g > 100 ; kcal 480 = 4*60 + 4*60 est parfaitement cohérent, ≤ 900, chaque macro ≤ 100 :
        // seule la règle de somme peut refuser.
        var (over, _) = await Find("poudre", OffFake.Product("Poudre", kcal: 480, prot: 60, carb: 60, fat: 0));
        // 50 + 50 + 0 = 100 pile : accepté
        var (exact, _) = await Find("poudre", OffFake.Product("Poudre", kcal: 400, prot: 50, carb: 50, fat: 0));
        // 100,01 : refusé (50 + 50 + 0,01)
        var (justOver, _) = await Find("poudre", OffFake.Product("Poudre", kcal: 400, prot: 50, carb: 50, fat: 0.01));
        Assert.Null(over);
        Assert.NotNull(exact);
        Assert.Null(justOver);
    }

    [Fact]
    public async Task Valeurs_en_chaines_numeriques_sont_acceptees()
    {
        var (food, _) = await Find("riz basmati",
            OffFake.Product("Riz basmati", kcal: "350", prot: "8.5", carb: "77", fat: "1.0"));

        Assert.NotNull(food);
        Assert.Equal(350m, food!.KcalPer100g);
        Assert.Equal(8.5m, food.ProteinsPer100g);
    }

    [Fact]
    public async Task Un_candidat_avec_un_mot_en_plus_est_ecarte_meme_s_il_est_beaucoup_plus_complet()
    {
        var (food, _) = await Find("riz basmati",
            OffFake.Product("Riz basmati bio", kcal: 340, prot: 8, carb: 75, fat: 1, completeness: 0.99),
            OffFake.Product("Riz basmati", kcal: 350, prot: 8, carb: 77, fat: 1, completeness: 0.2));

        Assert.Equal("Riz basmati", food!.Name);
        Assert.Equal(350m, food.KcalPer100g);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_nom_egal_le_produit_le_plus_complet_l_emporte_quel_que_soit_l_ordre(bool completeFirst)
    {
        var complete = OffFake.Product("Riz basmati", kcal: 351, prot: 8, carb: 77, fat: 1, completeness: 1.4); // peut dépasser 1
        var poor = OffFake.Product("Riz basmati", kcal: 349, prot: 8, carb: 77, fat: 1, completeness: 0.3);

        var (food, _) = completeFirst
            ? await Find("riz basmati", complete, poor)
            : await Find("riz basmati", poor, complete);

        Assert.Equal(351m, food!.KcalPer100g);
    }

    [Fact]
    public async Task Produit_valide_apres_des_produits_invalides_est_bien_choisi()
    {
        var (food, _) = await Find("riz basmati",
            OffFake.Product(null),                                                        // sans nom
            OffFake.Product("Riz basmati", omitFat: true),                                // macro manquante
            OffFake.Product("Riz basmati", kcal: 500, prot: 1, carb: 1, fat: 1),          // incohérent
            OffFake.Product("Pâtes", kcal: 360, prot: 12, carb: 72, fat: 1.5),            // autre nom
            OffFake.Product("Riz basmati", kcal: 352, prot: 8, carb: 78, fat: 0.5));      // le bon

        Assert.NotNull(food);
        Assert.Equal(352m, food!.KcalPer100g);
    }

    [Fact]
    public async Task Les_accents_et_la_casse_ne_gênent_pas_la_correspondance()
    {
        var (food, _) = await Find("CRÈME fraîche", OffFake.Product("Creme fraiche"));
        Assert.NotNull(food);
    }

    // ---------- 3. Pannes : une seule requête, aucune relance, jamais d'exception ----------

    public static IEnumerable<object[]> Pannes() => new[]
    {
        new object[] { "HTTP 503", (Func<FakeHttpHandler>)(() => FakeHttpHandler.Failing(HttpStatusCode.ServiceUnavailable)) },
        new object[] { "HTTP 429", (Func<FakeHttpHandler>)(() => FakeHttpHandler.Failing(HttpStatusCode.TooManyRequests)) },
        new object[] { "HTTP 500", (Func<FakeHttpHandler>)(() => FakeHttpHandler.Failing(HttpStatusCode.InternalServerError)) },
        new object[] { "JSON invalide", (Func<FakeHttpHandler>)(() => OffFake.Returning("<html>pas du json")) },
        new object[] { "corps vide", (Func<FakeHttpHandler>)(() => OffFake.Returning("")) },
        new object[] { "products absent", (Func<FakeHttpHandler>)(() => OffFake.Returning("{\"count\":0,\"page\":1}")) },
        new object[] { "products null", (Func<FakeHttpHandler>)(() => OffFake.Returning("{\"products\":null}")) },
        new object[] { "products pas un tableau", (Func<FakeHttpHandler>)(() => OffFake.Returning("{\"products\":\"x\"}")) },
        new object[] { "products vide", (Func<FakeHttpHandler>)(() => OffFake.Empty()) },
        new object[] { "racine tableau", (Func<FakeHttpHandler>)(() => OffFake.Returning("[]")) },
        new object[] { "produit non objet", (Func<FakeHttpHandler>)(() => OffFake.Returning("{\"products\":[1,\"a\",null]}")) },
        new object[] { "nutriments absent", (Func<FakeHttpHandler>)(() => OffFake.Returning("{\"products\":[{\"product_name\":\"Riz basmati\"}]}")) },
        new object[] { "exception réseau", (Func<FakeHttpHandler>)(() => new FakeHttpHandler(_ => throw new HttpRequestException("connexion refusée"))) },
    }.AsEnumerable();

    [Theory]
    [MemberData(nameof(Pannes))]
    public async Task Panne_ou_reponse_inexploitable_renvoie_null_sans_exception_et_sans_relance(
        string cas, Func<FakeHttpHandler> make)
    {
        var handler = make();

        var food = await OffFake.Service(handler).FindAsync("riz basmati");

        Assert.True(food == null, "cas : " + cas);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Timeout_renvoie_null_sans_exception_et_sans_relance()
    {
        var handler = new HangingHttpHandler();
        var sw = System.Diagnostics.Stopwatch.StartNew();

        var food = await OffFake.Service(handler, timeout: TimeSpan.FromMilliseconds(100)).FindAsync("riz basmati");
        sw.Stop();

        Assert.Null(food);
        Assert.Equal(1, handler.CallCount);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), $"durée {sw.Elapsed}");
    }

    // ---------- Garde : pas de permis ni de réseau pour un nom inexploitable ----------

    [Theory]
    [InlineData("TOO_LONG")]
    [InlineData("x")]
    [InlineData("X ")]
    [InlineData("de la")]
    [InlineData("Du, des & les")]
    [InlineData("123")]
    [InlineData("1 2 3")]
    [InlineData("!!!")]
    public async Task Nom_inexploitable_aucune_requete_et_aucun_permis_consomme(string name)
    {
        if (name == "TOO_LONG") name = new string('a', 101);
        var handler = OffFake.Echo();
        using var limiter = OffFake.Limiter(1);
        var svc = OffFake.Service(handler, limiter);

        Assert.Null(await svc.FindAsync(name));
        Assert.Equal(0, handler.CallCount);

        // le permis unique est intact : la recherche valide suivante passe
        var food = await svc.FindAsync("riz basmati");
        Assert.NotNull(food);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Nom_de_100_caracteres_pile_part_sur_le_reseau_101_non()
    {
        var handler = OffFake.Echo();
        var svc = OffFake.Service(handler);

        Assert.NotNull(await svc.FindAsync(new string('a', 100)));
        Assert.Null(await svc.FindAsync(new string('a', 101)));
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Nom_avec_un_mot_exploitable_et_des_mots_vides_part_sur_le_reseau()
    {
        var handler = OffFake.Echo();
        Assert.NotNull(await OffFake.Service(handler).FindAsync("de la crème"));
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Annulation_demandee_par_l_appelant_remonte_et_n_est_pas_prise_pour_une_panne()
    {
        var handler = new HangingHttpHandler();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => OffFake.Service(handler).FindAsync("riz basmati", cts.Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Nom_vide_ne_fait_aucune_requete(string name)
    {
        var handler = OffFake.Returning(OffFake.Json(OffFake.Product("Riz basmati")));

        Assert.Null(await OffFake.Service(handler).FindAsync(name));
        Assert.Equal(0, handler.CallCount);
    }

    // ---------- 7. Requête envoyée ----------

    [Fact]
    public async Task User_Agent_vient_de_la_configuration()
    {
        string? ua = null;
        var handler = new FakeHttpHandler(r => { ua = string.Join(" ", r.Headers.GetValues("User-Agent")); return OffFake.Ok(OffFake.Json()); });
        var svc = OffFake.Service(handler, config: OffFake.Config(userAgent: "CoachFlow/9.9 (test)"));

        await svc.FindAsync("riz");

        Assert.Equal("CoachFlow/9.9 (test)", ua);
    }

    [Fact]
    public async Task User_Agent_par_defaut_est_present_et_ne_contient_pas_d_adresse_email()
    {
        string? ua = null;
        var handler = new FakeHttpHandler(r => { ua = string.Join(" ", r.Headers.GetValues("User-Agent")); return OffFake.Ok(OffFake.Json()); });
        var svc = OffFake.Service(handler, config: OffFake.Config());

        await svc.FindAsync("riz");

        Assert.False(string.IsNullOrWhiteSpace(ua));
        Assert.DoesNotContain("@", ua);
    }

    [Fact]
    public async Task User_Agent_vide_dans_la_configuration_retombe_sur_le_defaut()
    {
        string? ua = null;
        var handler = new FakeHttpHandler(r => { ua = string.Join(" ", r.Headers.GetValues("User-Agent")); return OffFake.Ok(OffFake.Json()); });
        var svc = OffFake.Service(handler, config: OffFake.Config(userAgent: "  "));

        await svc.FindAsync("riz");

        Assert.False(string.IsNullOrWhiteSpace(ua));
    }

    [Fact]
    public async Task Le_nom_saisi_est_encode_dans_l_url_et_les_parametres_ne_sont_pas_corrompus()
    {
        const string name = "Crème d'amande & noix = bon";
        Uri? uri = null;
        var handler = new FakeHttpHandler(r => { uri = r.RequestUri; return OffFake.Ok(OffFake.Json()); });

        await OffFake.Service(handler).FindAsync("  " + name + "  ");

        Assert.NotNull(uri);
        Assert.Equal("off.invalid", uri!.Host);
        Assert.Equal("/cgi/search.pl", uri.AbsolutePath);
        var q = System.Web.HttpUtility.ParseQueryString(uri.Query);
        Assert.Equal(name, q["search_terms"]);                 // aller-retour exact (espaces autour retirés)
        Assert.Contains("%26", uri.OriginalString);            // & encodé
        Assert.Contains("%3D", uri.OriginalString);            // = encodé
        Assert.DoesNotContain(" ", uri.OriginalString);        // espace encodé
        // « & » et « = » du nom n'ont pas créé de paramètres parasites
        var keys = q.AllKeys.OrderBy(k => k).ToArray();
        Assert.Equal(
            new[] { "action", "fields", "json", "page_size", "search_simple", "search_terms", "tag_0", "tag_contains_0", "tagtype_0" },
            keys);
        Assert.Equal("1", q["json"]);
        var fields = q["fields"]!.Split(',');
        Assert.DoesNotContain("brands", fields);
        Assert.Equal(new[] { "completeness", "countries_tags", "nutriments", "product_name", "product_name_fr" },
            fields.OrderBy(f => f).ToArray());
    }

    [Fact]
    public async Task La_recherche_est_restreinte_a_la_france()
    {
        Uri? uri = null;
        var handler = new FakeHttpHandler(r => { uri = r.RequestUri; return OffFake.Ok(OffFake.Json()); });

        await OffFake.Service(handler).FindAsync("riz");

        var q = System.Web.HttpUtility.ParseQueryString(uri!.Query);
        Assert.Equal("countries", q["tagtype_0"]);
        Assert.Equal("contains", q["tag_contains_0"]);
        Assert.Equal("france", q["tag_0"]);
    }

    [Fact]
    public async Task Requete_en_GET_avec_Accept_json_et_BaseUrl_de_la_configuration_sans_slash_final()
    {
        HttpMethod? method = null; string? accept = null; Uri? uri = null;
        var handler = new FakeHttpHandler(r =>
        {
            method = r.Method; uri = r.RequestUri; accept = string.Join(",", r.Headers.GetValues("Accept"));
            return OffFake.Ok(OffFake.Json());
        });
        var svc = OffFake.Service(handler, config: OffFake.Config(baseUrl: "https://autre.invalid/"));

        await svc.FindAsync("riz");

        Assert.Equal(HttpMethod.Get, method);
        Assert.Equal("application/json", accept);
        Assert.Equal("autre.invalid", uri!.Host);
        Assert.Equal("/cgi/search.pl", uri.AbsolutePath);
    }

    // ---------- 5. Limite de débit ----------

    [Fact]
    public async Task Avec_un_limiteur_a_N_permis_la_recherche_N_plus_1_ne_part_pas_sur_le_reseau()
    {
        var handler = OffFake.Echo();
        using var limiter = OffFake.Limiter(3);
        var svc = OffFake.Service(handler, limiter);

        var results = new List<OpenFoodFactsService.OffFood?>();
        foreach (var n in new[] { "riz", "pates", "quinoa", "lentilles" })
            results.Add(await svc.FindAsync(n));

        Assert.Equal(3, handler.CallCount);
        Assert.NotNull(results[0]); Assert.NotNull(results[1]); Assert.NotNull(results[2]);
        Assert.Null(results[3]);
    }

    [Fact]
    public async Task Une_recherche_refusee_par_le_limiteur_ne_consomme_pas_de_permis_supplementaire_et_n_attend_pas()
    {
        var handler = OffFake.Echo();
        using var limiter = OffFake.Limiter(1);
        var svc = OffFake.Service(handler, limiter);
        await svc.FindAsync("riz");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) Assert.Null(await svc.FindAsync("pates"));
        sw.Stop();

        Assert.Equal(1, handler.CallCount);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), "pas de file d'attente : la réponse est immédiate");
    }

    [Fact]
    public async Task Limiteur_par_defaut_6_recherches_partagees_entre_deux_instances()
    {
        // ATTENTION : seul test à utiliser le limiteur STATIQUE de production (tous les autres injectent le leur).
        // Il est isolé ici : un seul test, donc aucune interférence ; il ne tourne qu'une fois par processus de test
        // (une seconde exécution dans le même processus, ex. test runner « live », échouerait car la fenêtre de 60 s
        // n'est pas écoulée). La durée de la fenêtre (60 s) n'est pas vérifiée : attendre 1 min n'est pas raisonnable.
        var handler = OffFake.Echo();
        var a = OffFake.ServiceWithDefaultLimiter(handler);
        var b = OffFake.ServiceWithDefaultLimiter(handler);

        var ok = 0;
        for (var i = 0; i < 3; i++) if (await a.FindAsync($"aliment a{i}") != null) ok++;
        for (var i = 0; i < 3; i++) if (await b.FindAsync($"aliment b{i}") != null) ok++;
        Assert.Equal(6, ok);
        Assert.Equal(6, handler.CallCount);
        Assert.Equal(6, OpenFoodFactsService.MaxSearchesPerMinute);

        // 7e : refusée, quelle que soit l'instance
        Assert.Null(await a.FindAsync("aliment a9"));
        Assert.Null(await b.FindAsync("aliment b9"));
        Assert.Equal(6, handler.CallCount);
    }
}
