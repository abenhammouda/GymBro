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
