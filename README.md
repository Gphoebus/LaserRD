# LaserRD – Complément SolidWorks 2025 pour découpe laser Ruida (.rd)

**LaserRD** transforme une pièce SolidWorks en programme **.rd** prêt pour une découpeuse laser CO₂ pilotée par un contrôleur **Ruida RDC6442G** (format lu aussi par RDWorks / RDCAM). Tout se fait dans un panneau à gauche de SolidWorks, sans passer par un DXF ni par un autre logiciel.

<p align="center">
  <img src="docs/panneau_travail.png" alt="Panneau « Découpe laser (.rd) » dans SolidWorks : onglets Travail, Bibliothèque et Configuration" width="320">
</p>

## Description du projet

Projet pédagogique pour la terminale STI2D / NSI : relier la conception 3D (SolidWorks) à la fabrication (découpe et gravure laser), en tenant compte du **kerf** pour que les pièces sortent à la cote.

### Fonctionnalités

- **Projection** de la pièce sur une face plane ou un plan de référence (vue de dessus de la plaque).
- **Tracés (calques)** : chaque tracé regroupe des entités (arêtes, esquisses, faces) avec son type de travail et ses réglages. Chaque tracé devient un calque du .rd, avec sa couleur.
- **Découpe avec kerf** : le trajet du laser est décalé de kerf/2 (côté *out*, *in* ou *on*). Les trous restent eux aussi à la cote. Les trous sont découpés avant les contours extérieurs.
- **Gravure** : les surfaces sont remplies de lignes au pas choisi (forme quelconque, trous et îlots compris), et les arêtes ou esquisses sont gravées en trait.
- **Passes multiples** pour la découpe et pour la gravure.
- **Bibliothèque de matériaux** modifiable : vitesse, puissances, kerf, côté, passes, réglages de gravure. Elle peut être partagée sur le réseau entre les postes de la salle.
- **Configuration** enregistrée automatiquement : contrôleur, orientation, démarrage du cycle (position actuelle, origine définie ou zéro machine, avec la grille 3 × 3 comme RDWorks), dossiers, zone de travail.
- **Compte rendu** après chaque enregistrement : dimensions, calques dans l'ordre d'exécution, avertissements.
- **Aide intégrée** au format HTML : [Aide/LaserRD_aide.html](Aide/LaserRD_aide.html). Elle décrit tous les onglets et la démarche pas à pas. Pour la lire, téléchargez le fichier et ouvrez-le dans un navigateur, ou cliquez le bouton *Aide* de l'onglet Configuration.

### Format .rd

Le format .rd est propriétaire et n'est pas documenté par Ruida. L'encodeur de LaserRD reprend la structure produite par le logiciel libre [MeerK40t](https://github.com/meerk40t/meerk40t) (module Ruida, licence MIT), issu de la rétro-ingénierie communautaire. Il utilise la clé de brouillage 0x88 des contrôleurs RDC644x. Les fichiers générés sont relus sans commande inconnue par le décodeur de MeerK40t. **Faites toujours un premier essai à faible puissance**, avec la fonction *Cadre (Frame)* du pupitre.

### Arborescence

```
LaserRD.sln                   Solution Visual Studio (à ouvrir)
LaserRD.csproj                Complément (C#, .NET Framework 4.8, x64)
*.cs                          Panneau, extraction de la géométrie SolidWorks, enregistrement COM
Core/                         Géométrie 2D, kerf, remplissage, encodeur .rd, bibliothèque, configuration
Aide/LaserRD_aide.html        Aide utilisateur
Icons/                        Icônes du complément
lib/                          DLL SolidWorks à copier sur chaque poste (non fournies)
installer.bat                 Enregistrement du complément (administrateur)
desinstaller.bat              Désenregistrement
trouver_dll_solidworks.bat    Copie des DLL SolidWorks dans lib\
materials.json                Bibliothèque fournie par défaut
Tests/                        Tests hors SolidWorks (géométrie, kerf, .rd), .NET 8
Exemple/                      Exemple de .rd et d'aperçu .svg
docs/                         Images de ce README
```

## Installation

### Prérequis

- Windows 10 ou 11, 64 bits.
- **SolidWorks 2025** (version 33.x).
- **Visual Studio 2022** (Community suffit) avec la charge de travail *Développement .NET Desktop* et le *Pack de ciblage .NET Framework 4.8*.
- Des droits **administrateur** pour l'enregistrement du complément.

### 1. Récupérer le projet

Clonez le dépôt (dans Visual Studio : *Git > Cloner un dépôt*, adresse `https://github.com/Gphoebus/LaserRD.git`), ou téléchargez-le en ZIP (*Code > Download ZIP*) puis décompressez-le, par exemple dans `D:\LaserRD`.

### 2. Copier les DLL de SolidWorks

Le projet a besoin de trois DLL d'interopérabilité livrées avec SolidWorks (elles ne sont pas dans le dépôt) :

```
SolidWorks.Interop.sldworks.dll
SolidWorks.Interop.swconst.dll
SolidWorks.Interop.swpublished.dll
```

- **Méthode automatique** : double-cliquez `trouver_dll_solidworks.bat`. Il cherche la version la plus récente de SolidWorks et copie les 3 DLL dans `lib\`.
- **Méthode manuelle** : copiez-les depuis `C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist\` vers `lib\`.

> Si plusieurs versions de SolidWorks sont installées, vérifiez que les DLL viennent bien de la version **2025** : clic droit, *Propriétés*, onglet *Détails*, version 33.x.

### 3. Compiler

1. **Fermez SolidWorks.** Sinon la DLL du complément reste verrouillée et l'ancienne version continue d'être chargée.
2. Ouvrez `LaserRD.sln` dans Visual Studio.
3. Choisissez la configuration **Release** et la plateforme **x64**.
4. *Générer > Régénérer la solution*.

Résultat : `bin\Release\LaserRD.dll`, avec les dossiers `Icons\` et `Aide\` et le fichier `materials.json`.

### 4. Enregistrer le complément

Clic droit sur `installer.bat`, puis **Exécuter en tant qu'administrateur**.

Le script vérifie que SolidWorks est fermé, débloque les fichiers venant d'un ZIP, puis enregistre la DLL avec `RegAsm /codebase`.

### 5. Activer dans SolidWorks

1. Lancez SolidWorks et ouvrez une pièce.
2. *Outils > Compléments* : cochez **LaserRD** dans les deux colonnes (*Compléments actifs* et *Démarrage*).
3. L'onglet **Laser RD** apparaît dans le CommandManager. Cliquez **Export découpe laser (.rd)** pour ouvrir le panneau.
4. Onglet **Configuration** : vérifiez le contrôleur (RDC6442G), le démarrage du cycle et le dossier des programmes (par exemple la clé USB).

### Mise à jour

Fermez SolidWorks, remplacez les fichiers, régénérez en Release x64, puis relancez `installer.bat` en administrateur.

### Désinstallation

Fermez SolidWorks, puis lancez `desinstaller.bat` en administrateur.

### En cas de problème

- Journal du complément : `%APPDATA%\LaserRD\log.txt`.
- Réglages et bibliothèque personnelle : `%APPDATA%\LaserRD\`.
- Le complément se décoche tout seul : relancez `installer.bat` en administrateur, SolidWorks étant fermé, et consultez le journal.

## Utilisation rapide

1. **Plaque** : sélectionnez la face du dessus (ou le *Plan de dessus*).
2. **Tracés** : pour chaque tracé, choisissez le type (Découpe / Gravure) puis sélectionnez ses contours ou surfaces.
3. **Réglages** : choisissez le matériau. Pour la découpe, vérifiez le kerf (mesuré) et le côté *out : pièce à la cote*.
4. **Programme .rd** : cliquez *Enregistrer le programme .rd*, puis contrôlez le fichier dans RDWorks / RDCAM.

La démarche complète, avec la mesure du kerf d'un matériau, est détaillée dans l'[aide](Aide/LaserRD_aide.html).

## Limites connues

- Pièces uniquement (pas d'assemblages ni de mises en plan).
- Gravure vectorielle (lignes de remplissage) ; le mode balayage natif Ruida n'est pas utilisé.
- Kerf appliqué aux contours fermés seulement.
- Testé sur SolidWorks 2025 SP5. Les autres versions n'ont pas été vérifiées.

## Licence

Ce projet est distribué sous **licence MIT** (voir le fichier [LICENSE](LICENSE)). En résumé, chacun peut utiliser, copier, modifier et redistribuer le code, y compris en classe, dans un établissement ou dans un projet d'élèves, à condition de conserver la mention de copyright et le texte de la licence. Le logiciel est fourni sans garantie.

Les DLL d'interopérabilité de SolidWorks ne font pas partie du projet : elles restent la propriété de Dassault Systèmes et ne sont pas distribuées.

## Remerciements

- [MeerK40t](https://github.com/meerk40t/meerk40t) pour la documentation du format Ruida.

---

Phoebus du F.L.A.L.
