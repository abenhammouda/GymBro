# Backlog CoachFlow

Un besoin par bloc. Statuts : `proposé` → `validé` → `en cours` → `livré`.
Seul le propriétaire du projet passe un besoin à `validé`.

Modèle d'un besoin :

```
## B-000 — Titre court
- **Statut** : proposé
- **Source** : d'où vient le besoin (concurrents observés, constat technique, demande)
- **Valeur client** : ce que le coach ou l'adhérent y gagne
- **Coût de fonctionnement estimé** : par usage, et par coach et par mois
- **Description** : ce qui est attendu, en quelques lignes
```

---

## B-001 — Quota IA mensuel par palier d'abonnement
- **Statut** : en cours
- **Source** : constat technique — aucun plafond sur les appels Gemini (import vidéo, macros des repas).
- **Valeur client** : un nombre d'analyses IA clair par abonnement, visible dans l'application.
- **Coût de fonctionnement estimé** : aucun coût ajouté. Plafonne la dépense Gemini par coach : au plus 100 (Starter), 300 (Pro) ou 1 000 (Premium) appels par mois (relevés le 17/12/2026, au lieu de 30 / 150 / 500). Avec gemini-3.5-flash-lite, un appel coûte ~0,0005 $ : au plus ~0,50 $ par mois pour un coach Premium.
- **Description** : champ `MonthlyAiAnalyses` sur les paliers, journal `AiUsageLog`, service `AiQuotaService` consulté juste avant chaque appel Gemini. Quota épuisé : l'import vidéo continue sans détection, le calcul de macros est refusé avec un message. Compteur affiché dans l'import en masse et la page repas. Inclut deux économies : ne plus effacer le cache négatif des aliments au démarrage, et dédoublonner les ingrédients d'un même repas.

## B-005 — Open Food Facts avant Gemini pour les macros des aliments
- **Statut** : en cours
- **Source** : demande du propriétaire du projet — préférer une base d'aliments externe gratuite à un appel LLM.
- **Valeur client** : des macros réelles (y compris produits de marque) au lieu d'une estimation, et un quota IA qui s'use moins vite.
- **Coût de fonctionnement estimé** : nul (API gratuite, sans clé). Réduit les appels Gemini. Contrainte : 10 recherches par minute pour toute l'application (limite par adresse IP du serveur, bannissement possible au-delà), donc limiteur global obligatoire.
- **Description** : nouvel ordre de résolution d'un ingrédient : cache `FoodAliasCache` → CIQUAL → Open Food Facts (recherche plein texte, résultat gardé seulement si le nom correspond bien et que les quatre macros sont présentes et cohérentes) → Gemini sous quota. Un résultat Open Food Facts est mis en cache comme les autres et marqué comme tel (`Source`), et la source est affichée au coach (obligation d'attribution de la licence ODbL). Panne, lenteur ou limite atteinte côté Open Food Facts : on passe à l'étape suivante sans rien mettre en cache négatif. Ne consomme jamais de quota IA.

## B-002 — Sortir les secrets de `appsettings.json`
- **Statut** : en cours (code fait le 16/12/2026 ; reste : renouveler les clés, configurer l'hébergeur)
- **Source** : constat technique — clés Gemini, SendGrid, Pexels, secret JWT et chaînes de connexion en clair dans un fichier suivi par git.
- **Valeur client** : aucune directe ; évite qu'un tiers consomme les quotas payants ou accède à la base.
- **Coût de fonctionnement estimé** : nul. Évite un coût non maîtrisé en cas de fuite de clé.
- **Description** : renouveler toutes les clés, les déplacer en user-secrets (local) et variables d'environnement (hébergeur), retirer le fichier du suivi git.
- **Constat du 16/12/2026** : Google a désactivé la clé Gemini (« reported as leaked ») ; le dépôt GitHub est public, la clé y était depuis mai.

## B-003 — Appliquer la limite de clients du palier
- **Statut** : proposé
- **Source** : constat technique — `SubscriptionTier.MaxClients` n'est lu nulle part ; `CreateCoachClient` prend le `CoachId` dans le corps de la requête au lieu du token.
- **Valeur client** : des abonnements qui correspondent à ce qui est vendu.
- **Coût de fonctionnement estimé** : nul.
- **Description** : refuser l'ajout d'un client au-delà de `MaxClients`, et lire l'identité du coach dans le token. Limites décidées le 17/12/2026 : 50 adhérents (Starter), 100 (Pro), 500 (Premium).

## B-004 — Maîtriser le stockage des vidéos
- **Statut** : proposé
- **Source** : constat technique — les vidéos importées ne sont jamais supprimées du disque, aucune limite de stockage par coach, aucun contrôle de type de fichier côté serveur.
- **Valeur client** : aucune directe.
- **Coût de fonctionnement estimé** : réduit le disque consommé chez l'hébergeur ; à chiffrer selon l'offre.
- **Description** : supprimer le fichier quand l'exercice est supprimé, plafonner le stockage par palier, vérifier l'extension et la taille côté serveur.

## B-006 — Parrainage entre coachs
- **Statut** : proposé
- **Source** : demande du propriétaire du projet (17/12/2026) : attirer des coachs par le bouche-à-oreille plutôt que par une période gratuite.
- **Valeur client** : le coach parrain gagne un mois gratuit pour chaque coach qu'il fait venir ; le filleul peut aussi recevoir un avantage de bienvenue.
- **Coût de fonctionnement estimé** : aucun coût technique (pas de service externe). Coût commercial : un mois d'abonnement offert par parrainage réussi (29,99 à 149,99 TND).
- **Description** : chaque coach a un lien de parrainage personnel. Un coach inscrit par ce lien est rattaché à son parrain. Quand le filleul paie son premier mois, le parrain reçoit un mois gratuit sur son palier. Garde-fous : pas d'auto-parrainage, récompense seulement après un vrai paiement, plafond de mois offerts par an.

## B-007 — Mot de passe oublié
- **Statut** : en cours pour les coachs sur le site web (validé par le propriétaire le 17/12/2026 ; adhérents et mobile plus tard)
- **Source** : demande du propriétaire du projet (17/12/2026). Constat technique : aucun moyen de réinitialiser un mot de passe ; le code de vérification existant n'a pas de limite d'essais, est stocké en clair, et `send-verification-code` répond « User not found » (on peut savoir si un compte existe).
- **Valeur client** : un coach ou un adhérent qui a oublié son mot de passe retrouve l'accès seul, sans passer par le support.
- **Coût de fonctionnement estimé** : un e-mail par demande, gratuit ou quasi gratuit au volume attendu (SMTP Gmail en test, Brevo en ligne, offre gratuite à vérifier au déploiement). Pas de SMS (payant vers la Tunisie).
- **Description** : lien « Mot de passe oublié ? » sur la connexion web et mobile ; saisie de l'e-mail ; code à 6 chiffres par e-mail, valable 10 minutes ; saisie du code et du nouveau mot de passe. Réutilise `VerificationCode` / `VerificationCodeExpiry` et `EmailService`. Garde-fous : même réponse que le compte existe ou non, blocage après 5 essais, code stocké haché, limite de demandes par adresse, révocation des refresh tokens après le changement. Sert aussi à définir un mot de passe sur un compte créé par Google (B-008).

## B-008 — Connexion avec Google pour les coachs (site web)
- **Statut** : en cours (validé par le propriétaire le 17/12/2026 ; boutons séparés « S'inscrire avec Google » et « Continuer avec Google »)
- **Source** : demande du propriétaire du projet (17/12/2026).
- **Valeur client** : inscription et connexion en un clic, sans mot de passe à retenir.
- **Coût de fonctionnement estimé** : nul (connexion Google gratuite, vérification du jeton côté serveur avec `Google.Apis.Auth`).
- **Description** : bouton « Continuer avec Google » sur la connexion et l'inscription coach du site web. Le backend vérifie le jeton Google puis : compte existant avec la même adresse → rattachement, seulement si Google indique l'adresse comme vérifiée ; sinon création d'un compte coach avec le palier par défaut. Le compte peut ne pas avoir de mot de passe (B-007 permet d'en définir un). Identifiant client Google à ranger hors du dépôt (voir Secrets dans CLAUDE.md). Inscription en un clic, sans formulaire. Un e-mail de bienvenue par inscription (SMTP : Gmail en test, Brevo en ligne), avec un lien pour définir un mot de passe facultatif.

## B-009 — Connexion avec Google et Apple pour les adhérents (app mobile)
- **Statut** : proposé
- **Source** : demande du propriétaire du projet (17/12/2026).
- **Valeur client** : l'adhérent rejoint son coach sans créer de mot de passe.
- **Coût de fonctionnement estimé** : nul côté services. Coût de mise en œuvre plus élevé : identifiants Google Android, iOS et web, version de développement de l'app (ne marche pas dans Expo Go).
- **Description** : boutons Google et Apple dans l'app Expo, même logique de rattachement que B-008. « Se connecter avec Apple » est requis par la règle 4.8 de l'App Store dès qu'on propose Google sur iOS. Dépend de B-008 (vérification du jeton côté serveur).

## B-010 — Accès réservé au coach et à l'adhérent concernés
- **Statut** : en cours (validé par le propriétaire et développé le 25/12/2026 ; reste : essai par le propriétaire)
- **Source** : constat technique du 25/12/2026. `GET /api/coachclients` renvoie toutes les relations avec les noms à tout utilisateur connecté ; création d'une relation, changement de statut et fiche client ne vérifient pas que l'appelant est concerné.
- **Valeur client** : les données de santé, photos et messages ne sont visibles que par l'adhérent et son coach.
- **Coût de fonctionnement estimé** : nul.
- **Description** : sur chaque route qui reçoit un `coachClientId`, un `adherentId` ou un `coachId`, lire l'identité dans le token et vérifier la relation (fiche client, statut, plan macro, bilans, séances et repas planifiés, conversations SignalR comprises). Revoir aussi les routes ouvertes sans connexion (`DebugController`, `FoodCheckController`). Un accès non autorisé répond 403 ou 404. Tests pour chaque route.

## B-011 — Invitation d'un adhérent par son coach
- **Statut** : en cours (validé par le propriétaire et développé le 25/12/2026 ; reste : essai par le propriétaire)
- **Source** : demande du propriétaire du projet (25/12/2026). Maquettes : « CoachFlow, écrans adhérent », parties 1 et 4.
- **Valeur client** : l'adhérent rejoint son coach en quelques clics, et rien ne démarre sans son accord.
- **Coût de fonctionnement estimé** : un e-mail par invitation, gratuit au volume attendu. Le partage du lien par WhatsApp ou SMS se fait depuis le téléphone du coach, sans coût.
- **Description** : le coach envoie un lien par e-mail ou le copie. Lien valable 7 jours, utilisable une fois, annulable tant qu'il n'est pas accepté. La relation démarre à l'acceptation. Un adhérent n'a qu'un seul coach actif (contrainte aussi en base) : pour en rejoindre un autre, il termine d'abord avec le premier. Il choisit ce qu'il partage avec le nouveau coach (poids et mesures, séances, photos) ; ses anciens messages ne sont jamais partagés, et l'ancien coach ne sait pas qui est le nouveau. L'acceptation respecte la limite de clients du palier (B-003). Dépend de B-010.

## B-012 — Espace web de l'adhérent
- **Statut** : en cours (validé par le propriétaire le 25/12/2026 ; étape 1 développée : connexion Google des adhérents, accueil, programme, séance, repas ; étape 2 développée : messages en direct, « Mon coach », messagerie du coach sur toutes ses pages ; reste : essai par le propriétaire, puis étape 3 « poids, mesures, bilan, photos »)
- **Source** : demande du propriétaire du projet (25/12/2026) : le web d'abord, le mobile des coachs et des adhérents plus tard.
- **Valeur client** : l'adhérent suit son programme, ses repas et ses progrès depuis un navigateur, sans installer d'application.
- **Coût de fonctionnement estimé** : pas d'IA. Stockage des photos de suivi à plafonner (voir B-004).
- **Description** : accueil, programme, séance en cours et terminée, repas à cocher, suivi (poids, mesures, photos), bilan de la semaine, messages, page « Mon coach ». Un adhérent n'écrit qu'à son coach actif, jamais à un autre adhérent. Écrans utilisables sur téléphone. Dépend de B-010 et B-011.

## B-013 — Fin du suivi et archivage
- **Statut** : proposé (règles validées par le propriétaire le 25/12/2026)
- **Source** : demande du propriétaire du projet (25/12/2026) : la relation peut s'arrêter à la fin du programme.
- **Valeur client** : une fin claire pour les deux, et l'adhérent ne perd pas son historique.
- **Coût de fonctionnement estimé** : un ou deux e-mails de rappel par fin de programme, gratuit au volume attendu.
- **Description** : le coach ou l'adhérent peut arrêter à tout moment, après confirmation. À la fin du programme, l'adhérent choisit de continuer ou de terminer ; sans réponse, le suivi s'arrête 7 jours après, avec un rappel. La relation est archivée, pas supprimée : l'adhérent garde son historique, la conversation devient lisible seulement, et l'ancien coach perd l'accès aux photos et aux mesures. Dépend de B-010.
