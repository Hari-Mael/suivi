# Suivi de classe — hôte Windows

Application de bureau Windows : hôte **C# .NET Framework 4.8** + **WebView2** (interface HTML existante)
+ **SQLite** pour les données. Logique métier et règles de limite en C#, côté hôte.

## Architecture

| Projet | Rôle |
|---|---|
| `SuiviDeClasse.Core` | Modèles, règles (100 000 total, 60 par classe, avertissement sous 15), service élèves, import, rendu de modèles. Aucune dépendance d'interface ni de base. |
| `SuiviDeClasse.Data` | Implémentation SQLite (System.Data.SQLite), transactions, requêtes paramétrées. |
| `SuiviDeClasse.Host` | Fenêtre WinForms, WebView2 (version fixe 109), pont JSON `suiviBridge.call(méthode, args)`. |
| `Host/Web` | Interface HTML servie depuis `https://suivi.local/` (aucun `file://`). |
| `SuiviDeClasse.Core.Tests` | Tests MSTest, sans base ni navigateur. |

Règle de sécurité : toutes les règles de limite sont appliquées en C#. Le HTML ne décide jamais seul.

## Prérequis de développement

- Visual Studio 2022 avec la charge « Développement desktop .NET » et le **.NET Framework 4.8 Development Tools**.
- Le langage est volontairement limité à **C# 7.3** (`LangVersion` dans chaque projet) pour rester compatible .NET Framework 4.8.
- Paquets NuGet, versions à vérifier avant le premier build :
  - `Microsoft.Web.WebView2` 1.0.1661.34 : vérifier qu'il accepte la version fixe 109.
  - `System.Data.SQLite.Core` 1.0.118 : binaire x64 (`PlatformTarget` = x64).
  - `Newtonsoft.Json` 13.0.3, `MSTest.TestAdapter` / `MSTest.TestFramework` 3.2.2, `Microsoft.NET.Test.Sdk` 17.9.0.

## Mise en place du runtime WebView2 (version fixe 109)

1. Télécharger « Microsoft Edge WebView2 Fixed Version Runtime » **x64, version 109** depuis la page
   Microsoft WebView2 (Fixed Version). C'est la dernière version compatible Windows 7.
2. Extraire le contenu dans `src/SuiviDeClasse.Host/bin/.../WebView2Runtime/`, à côté de `SuiviDeClasse.exe`.
   Sans ce dossier, l'application utilise le runtime Evergreen installé : impossible sous Windows 7.

## Compilation

1. Ouvrir Visual Studio, créer une solution, ajouter les quatre projets existants.
2. Restaurer les paquets NuGet, puis compiler en `Release | x64`.
3. Lancer les tests : Test Explorer, « Exécuter tous les tests ».

## Données

Base : `%LOCALAPPDATA%\SuiviDeClasse\suivi.db` (par utilisateur Windows). Pour un usage multi-postes ou une sauvegarde
centralisée, ce choix devra être discuté avec l'établissement. Sauvegarder ce fichier à l'arrêt de l'application.

## Compatibilité Windows 7 / 10 / 11

- Windows 7 SP1 : requis, avec les mises à jour du runtime WebView2 109 (vérifier les prérequis de cette version).
- Windows 7 n'est plus supporté par Microsoft : aucune mise à jour de sécurité. À signaler à l'établissement.
- Tests obligatoires sur machines réelles ou VM : Windows 7 SP1, Windows 10 22H2, Windows 11.

## État d'avancement

Fait (non compilé à ce stade) :
- Règles de limite, service élèves, import, rendu de modèles en C#, avec tests.
- Stockage SQLite, pont WebView2, page de contrôle de connexion.

À faire :
1. Adapter `index.html` : remplacer le `localStorage` du fichier actuel par `suiviBridge.call(...)`, et porter les vues
   une par une (liste, fiche élève, présence, notes, documents, modèles).
2. Export/import Excel (bibliothèque .NET, par exemple ClosedXML, à valider sur Win7).
3. Authentification : remplacer le code à 4 chiffres par un dérivé PBKDF2 (`Rfc2898DeriveBytes`).
4. Impression : `window.print()` du WebView2 ou API d'impression WebView2 ; QR codes.
5. Documents : prévoir un canal explicite pour le HTML de confiance (photo, QR), distinct des valeurs saisies.
