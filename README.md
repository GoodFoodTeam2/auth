# GoodFood Auth

Serveur d'authentification du POC GoodFood.

Le projet est développé progressivement, une User Story à la fois.

## Socle technique

- ASP.NET Core sur .NET 10.
- ASP.NET Core Identity et Entity Framework Core.
- SQL Server 2022 Developer dans Docker.
- JWT signés avec HMAC ; les secrets resteront hors du dépôt.
- xUnit et `WebApplicationFactory` pour les tests d'intégration.

Le dépôt contient volontairement une seule API et un seul projet de tests. Les
fonctionnalités d'inscription, de session et d'autorisation seront ajoutées sur
leurs branches respectives.

## Prérequis

- SDK .NET 10.
- Docker avec Docker Compose.

## Démarrer avec Docker

Copier le fichier d'exemple, puis remplacer le mot de passe par une valeur
locale forte qui ne sera pas versionnée :

```powershell
Copy-Item .env.example .env
```

Démarrer ensuite l'API, SQL Server et Mailpit :

```powershell
docker compose up -d --build
```

L'API est disponible sur `http://localhost:5001` et Swagger sur
`http://localhost:5001/swagger`. La base écoute sur `localhost:1433` et
l'interface Mailpit sur `http://localhost:8025`. Ces ports peuvent être
modifiés dans `.env`.

Au démarrage Docker, l'API attend que SQL Server soit prêt, applique les
migrations et initialise les rôles. Les données SQL Server et les clés de
protection des jetons de réinitialisation sont conservées dans des volumes
Docker.

Arrêter les conteneurs sans supprimer leurs données :

```powershell
docker compose down
```

## Démarrer sans Docker

Démarrer uniquement SQL Server et Mailpit :

```powershell
docker compose up -d sqlserver mailpit
```

Configurer la connexion de l'API dans la session de terminal, en utilisant le
mot de passe défini dans `.env` :

```powershell
$env:ConnectionStrings__DefaultConnection = "Server=localhost,1433;Database=GoodFoodAuth;User Id=sa;Password=<mot-de-passe-local>;TrustServerCertificate=True"
```

Appliquer ensuite manuellement les migrations :

```powershell
dotnet ef database update --project src/GoodFood.Auth.Api
```

La variable d'environnement doit également être présente lors du démarrage de
l'API.

Configurer aussi une clé de signature JWT d'au moins 32 caractères :

```powershell
$env:Jwt__SigningKey = "<cle-locale-aleatoire-d-au-moins-32-caracteres>"
```

Configurer enfin l'URL du frontend chargée de recevoir le lien de
réinitialisation :

```powershell
$env:PasswordReset__FrontendUrl = "<url-frontend>/reset-password"
```

## Compiler et tester

```powershell
dotnet restore GoodFood.Auth.sln
dotnet build GoodFood.Auth.sln --no-restore
dotnet test GoodFood.Auth.sln --no-build --no-restore
```

La CI exécute les tests avec la couverture, hors migrations (`coverage.runsettings`), puis vérifie les seuils :

```powershell
dotnet test GoodFood.Auth.sln --collect:"XPlat Code Coverage" --settings coverage.runsettings --results-directory coverage
python scripts/check-coverage.py (Get-ChildItem coverage -Recurse -Filter coverage.cobertura.xml).FullName 85 75
```

Seuils : 85 % des lignes et 75 % des branches. Les branches restantes sont des protections qu'une base en mémoire ne peut pas atteindre (transactions, règles Identity déjà filtrées par la validation des requêtes, migrations au démarrage).

## Santé et résilience (SCRUM-126)

- `GET /v1/health`, sans jeton : `200` `{"status":"up","database":"up"}`, ou `503` si SQL
  Server ne répond pas en 2 s. Kong l'interroge toutes les 5 s et écarte l'Auth après 3 échecs
  (`503` immédiat) jusqu'à 2 succès. Via Kong : `http://localhost:8000/auth/v1/health`.
- Envoi de l'e-mail de réinitialisation abandonné après 5 s (`Smtp__TimeoutSeconds`) : un
  serveur SMTP figé ne bloque plus la requête jusqu'au délai de Kong (10 s). L'échec est
  journalisé et la réponse reste `202`, comme pour une adresse inconnue.
- Arrêt propre sur `SIGTERM` (natif dans ASP.NET Core). Jetons sans état ; clés de
  Data Protection sur un volume : à partager (volume ou base) avant de lancer plusieurs instances.

## Décisions fonctionnelles validées

- Les inscriptions publiques créent uniquement des comptes `Client`.
- Un compte possède un seul rôle parmi `Client`, `Franchise`, `Admin`,
  `Courier` et `InternalService`.
- `Courier` désigne un livreur (microservice Livraison) : attribué par un
  administrateur, sans restaurant associé.
- Un franchisé est associé à un restaurant par un GUID fourni dans le JWT.
- Le premier compte administrateur sera créé manuellement.
- `InternalService` est seulement défini comme rôle dans le POC ; aucun flux
  machine-to-machine n'est prévu pour l'instant.
- Mailpit sera utilisé pour tester la réinitialisation du mot de passe dans
  l'US-03.

## Contrat d'autorisation JWT

La Gateway et les microservices valident la signature HMAC, l'issuer
`GoodFood.Auth` et l'audience `GoodFood.Services`.

Chaque JWT contient le claim `role`. Un compte `Franchise` contient également
un claim `restaurant_id` au format GUID. Le service métier propriétaire d'une
ressource restaurant reste responsable de vérifier que son identifiant
correspond à ce claim. Le service Auth ne vérifie pas l'existence du restaurant
et n'accède pas à la base de données du microservice Restaurant.

## Créer manuellement le premier administrateur

Inscrire d'abord le compte avec `POST /api/auth/register`, puis exécuter le
script suivant dans la base `GoodFoodAuth` en remplaçant l'adresse email. Avec
`sqlcmd`, ajouter l'option `-I` (`QUOTED_IDENTIFIER`), sans laquelle SQL Server refuse
la mise à jour de `RefreshSessions` et annule tout le script :

```bash
docker compose exec sqlserver /opt/mssql-tools18/bin/sqlcmd -C -I \
  -S localhost -U sa -P "<SQLSERVER_SA_PASSWORD>" -d GoodFoodAuth -Q "<script>"
```


```sql
DECLARE @NormalizedEmail nvarchar(256) = UPPER(N'admin@goodfood.fr');
DECLARE @UserId uniqueidentifier = (
    SELECT Id FROM AspNetUsers WHERE NormalizedEmail = @NormalizedEmail
);
DECLARE @AdminRoleId uniqueidentifier = (
    SELECT Id FROM AspNetRoles WHERE NormalizedName = N'ADMIN'
);

DELETE FROM AspNetUserRoles WHERE UserId = @UserId;
INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@UserId, @AdminRoleId);
UPDATE AspNetUsers SET RestaurantId = NULL WHERE Id = @UserId;
UPDATE RefreshSessions
SET RevokedAtUtc = SYSDATETIMEOFFSET()
WHERE UserId = @UserId AND RevokedAtUtc IS NULL;
```

Le compte pourra ensuite se connecter normalement et recevra le rôle `Admin`
dans son JWT. Aucun compte administrateur ni mot de passe n'est stocké dans le
dépôt.

## Branches

- `develop` : branche d'intégration.
- `chore/project-bootstrap` : initialisation commune du dépôt.
- une branche dédiée sera ensuite utilisée pour chaque User Story.

La branche d'initialisation n'est pas destinée à recevoir les développements
fonctionnels des User Stories.
