# CoachFlow

Application de coaching sportif : un coach suit ses adhérents (programmes, séances, repas, suivi hebdo, messagerie).

## Carte du projet

| Dossier | Contenu |
|---|---|
| `backend/src/CoachingApp.API` | API ASP.NET Core (.NET 9) : contrôleurs, `Program.cs`, hub SignalR `/hubs/message` |
| `backend/src/CoachingApp.Core` | Entités, DTOs, enums |
| `backend/src/CoachingApp.Infrastructure` | `Data/CoachingDbContext.cs`, services, migrations EF Core (SQL Server) |
| `backend/tests` | Tests xUnit du backend |
| `frontend-web` | Site du coach (React + Vite + TypeScript) |
| `frontend-mobile` | App de l'adhérent (Expo SDK 54, expo-router) |
| `docs/backlog.md` | Besoins fonctionnels et leur statut |
| `docs/veille/` | Notes de veille concurrentielle |

Il existe deux `DbContext` dans Infrastructure. Le seul utilisé par l'API est `CoachingDbContext` ; `CoachingAppDbContext` et `Models/Generated` sont du code généré non branché.

## Commandes

Depuis la racine du repo, sauf mention contraire.

- Build backend : `dotnet build backend/src/CoachingApp.API`
- Lancer le backend (port 5085) : `dotnet run --project backend/src/CoachingApp.API --launch-profile http`
- Migration : `dotnet ef migrations add <Nom> --context CoachingDbContext --project backend/src/CoachingApp.Infrastructure --startup-project backend/src/CoachingApp.API`
- Appliquer en local : même commande avec `database update`. Les migrations ne s'appliquent pas toutes seules au démarrage.
- Tests backend : `dotnet test backend/tests/CoachingApp.Tests`
- Site web (port 5173) : `npm run dev --prefix frontend-web`
- Types du web : `npx tsc -b` dans `frontend-web`. Le build complet échoue déjà sur des erreurs anciennes dans des fichiers non liés : ne juger que les fichiers touchés.

Comptes de test en base locale : voir `backend/SeedTestAccounts.sql` (coachs `*@coach.test`, `coach1@test.com`, adhérents `*@test.com`).

## Règle coût

Objectif permanent : garder le coût de fonctionnement de l'application le plus bas possible (IA, stockage, hébergement). Cette règle s'applique à tout changement.

1. **Le chemin gratuit d'abord.** Avant tout appel payant, passer par ce qui ne coûte rien : `ExerciseDictionary`, le cache `FoodAliasCache`, la table CIQUAL. Ne jamais contourner un cache existant.
2. **Tout appel payant passe par `AiQuotaService`.** Consommer le quota juste avant l'appel, jamais sur un chemin gratuit. Quota épuisé : la fonctionnalité continue sans IA, avec un message clair, jamais une erreur 500.
3. **Tout appel payant est journalisé** dans `AiUsageLog`, pour que l'usage réel soit mesurable.
4. **Pas d'appels en boucle non bornée.** Un appel par élément au maximum, dédoublonné, sans relance automatique coûteuse.
5. **Aucune nouvelle dépendance payante** (API, service cloud, modèle plus cher) sans un besoin `validé` au backlog qui la mentionne.
6. **Chaque besoin porte une estimation de coût** par usage et par coach et par mois, même approximative.

Services payants ou à quota aujourd'hui : Gemini (`GeminiVisionService`, `GeminiFoodNormalizerService`), e-mails SMTP (`EmailService`), Pexels (`PexelsImageService`). Les fichiers envoyés sont stockés sur le disque du serveur, sous `uploads/`.

## Chaîne de livraison

1. `veille-marche` observe les applications concurrentes et ajoute des besoins `proposé` dans `docs/backlog.md`.
2. Le propriétaire du projet passe lui-même un besoin à `validé`. Aucun agent ne le fait.
3. `dev-coachflow` implémente un seul besoin `validé`.
4. `revue-code` relit le diff et rend ses constats ; `dev-coachflow` corrige.
5. `tests-coachflow` écrit et lance les tests du besoin.

Aucun agent ne commite, ne pousse, ni ne touche à `appsettings.json`.

## Secrets

`appsettings.json` n'est plus suivi par git et ne contient aucun secret ; `appsettings.template.json` est le modèle versionné. Les secrets se rangent :
- en local, dans les user-secrets de `CoachingApp.API` : `dotnet user-secrets set "GeminiApi:ApiKey" "..." --project backend/src/CoachingApp.API` ;
- sur l'hébergeur, dans un `appsettings.Production.json` non versionné ou en variables d'environnement (`JwtSettings__SecretKey`, `GeminiApi__ApiKey`).

Connexion Google : l'ID client OAuth (non secret) va dans `GoogleAuth:ClientId` côté API et `VITE_GOOGLE_CLIENT_ID` dans `frontend-web/.env` (modèle : `.env.example`) ; vide, les boutons Google sont masqués. E-mails : envoi SMTP, section `Smtp` (`Host`, `Port`, `Username`, `Password`, `FromEmail`, `FromName`) ; Gmail avec un mot de passe d'application en test, Brevo prévu en ligne (réglages seulement, pas de code). Le mot de passe va dans les user-secrets. En développement sans ces réglages, les codes envoyés par e-mail sont écrits dans la sortie de l'API. `App:WebUrl` (adresse du site web) sert au lien de l'e-mail de bienvenue Google : à renseigner en production, sinon l'e-mail part sans lien.

Sans `JwtSettings:SecretKey` (32 octets minimum), l'API refuse de démarrer. Sans clé Gemini, elle tourne sans IA et ne consomme aucun quota. Ne jamais écrire une clé dans un fichier versionné : le dépôt GitHub est public.
