# LaserRD – Complément SolidWorks 2025 : export de découpe laser Ruida (.rd)

*Phoebus du F.L.A.L.*

**Aide complète** : `Aide\LaserRD_aide.html` (copiée dans `bin\Release\Aide\`), ouverte par le bouton *Aide : mode d'emploi de LaserRD* de l'onglet Configuration.

## Ce que fait le complément

Un panneau **PropertyManager** (à gauche, à la place de l'arbre de création), avec trois onglets (Travail, Bibliothèque, Configuration).

**Onglet « Travail »**

| Zone | Contenu |
|---|---|
| Projection | **Face ou plan de projection** (face plane de la plaque, ou plan de référence comme le Plan de dessus). |
| Tracés (calques) | Liste des tracés, comme les calques de RDWorks. Pour le tracé courant : type de travail **Découpe** ou **Gravure**, zone **Contours / surfaces du tracé**, nom. Boutons *Ajouter un tracé*, *Renommer le tracé*, *Supprimer le tracé*. Changer de tracé dans la liste range les entités et paramètres du tracé quitté et affiche ceux du tracé choisi. Au départ : deux tracés « Gravure » et « Découpe ». Si aucun tracé n'a d'entité, le contour de la face de projection est découpé. |
| Matériau | Liste déroulante de la bibliothèque : remplit les conditions de découpe et de gravure **du tracé courant** (chaque tracé garde ses propres paramètres, modifiables ensuite). |
| Conditions de découpe | Vitesse (mm/s), puissance max et min (%), kerf (mm), sens **out / in / on**, *Inverser le sens pour les trous*, **nombre de passes** (1 par défaut). |
| Conditions de gravure | Vitesse (mm/s), puissance (%), **pas entre les lignes** (mm), **nombre de passes** (1 par défaut), *Graver aussi le contour des surfaces*. |
| Programme .rd | Rappel du contrôleur et de l'orientation (réglés dans l'onglet Configuration), option **Enregistrer aussi le .svg**, dossier et nom du fichier, *Ouvrir le dossier*, bouton **Enregistrer le programme .rd...** (compte rendu affiché ensuite). |

**Onglet « Bibliothèque »** (éditeur complet, en 3 étapes) : **1. Choisir un matériau** (liste + boutons *Nouveau*, *Dupliquer*, *Supprimer* : un 2e clic dans les 5 s confirme la suppression) ; **2. Caractéristiques** (nom, épaisseur ; découpe : vitesse, puissance max/min, kerf, côté, passes ; gravure : vitesse, puissance, pas, passes) ; **3. Enregistrer** (bouton principal, avec l'état « ● Modifications non enregistrées » / « ✓ Enregistré »), plus *Copier l'onglet Travail* et *Fichier JSON*.

**Onglet « Configuration »** (enregistré **automatiquement** dans `%APPDATA%\LaserRD\config.json` à chaque modification ; boutons *Ouvrir le dossier* et *Valeurs d'usine*, ce dernier confirmé par un 2e clic). Les chemins se choisissent dans un **explorateur intégré au panneau** (lecteurs, clés USB, Documents, Bureau) : un clic sur un dossier ou un fichier remplit le champ. On n'utilise pas la fenêtre « Parcourir » de Windows, car une fenêtre modale ouverte pendant que le panneau est affiché faisait planter SolidWorks. Sous chaque chemin, une ligne indique s'il est valide.

| Réglage | Rôle |
|---|---|
| Contrôleur | **RDC6442G** par défaut (codage .rd avec la clé 0x88, commune aux RDC644x). |
| Dossier d'enregistrement des .rd | Dossier proposé dans l'onglet Travail (vide = dossier de la pièce). Ex. `E:\` pour la clé USB. |
| Fichier bibliothèque | Chemin du `materials.json` (vide = `%APPDATA%\LaserRD\materials.json`). Un dossier réseau donne la même bibliothèque à tous les postes. Si le fichier n'existe pas, la bibliothèque actuelle y est copiée. |
| Orientation du tracé | **Standard (comme RDWorks)** par défaut : le fichier est écrit vu de dessus, X vers la droite, Y vers le bas ; c'est le contrôleur qui tient compte du coin du zéro machine. Miroir gauche/droite, miroir haut/bas ou rotation 180° ne servent qu'à corriger une machine qui découperait à l'envers. |
| Démarrage du cycle | Déplacé ici depuis l'onglet Travail : position actuelle / origine définie / zéro machine, et grille 3 × 3 « point de la pièce sous la tête ». Mémorisé. |
| Zone de travail | Courses X / Y en mm ; si renseignées, le compte rendu prévient quand le travail dépasse. 0 = pas de contrôle. |

La zone **Gravure** accepte des **faces** (surface remplie de lignes horizontales aller-retour, espacées du *pas*) et des **arêtes / esquisses** (trait gravé). Algorithme de remplissage : 1) on essaie les contours exacts de la face (arêtes discrétisées, raboutées) et on hachure en pair-impair ; 2) si un contour ne se referme pas (face complexe, courbe...), on utilise le **maillage de la face** calculé par SolidWorks : chaque triangle projeté coupé par une ligne de balayage donne un intervalle, la réunion des intervalles donne les segments à graver. Cela marche pour n'importe quelle surface (plane, courbe, bords en splines, trous, îlots). Les lignes sont écrites en vectoriel (le mode balayage natif Ruida n'est pas documenté de façon fiable).

La projection peut se faire sur une **face plane** ou sur un **plan de référence** (ex. Plan de dessus) : indispensable pour graver toute la face du dessus, car une même face ne peut pas être dans deux zones de sélection.

## Conventions importantes

* **Vitesse en mm/s**, pas en mm/min : c'est l'unité des contrôleurs Ruida et de RDWorks. « 20 mm/min » serait 0,33 mm/s, beaucoup trop lent pour un laser CO2 ; la bibliothèque d'exemple contient donc PMMA 3 mm **20 mm/s** 100 % et Medium 4 mm **15 mm/s** 90 %.
* **Kerf = largeur du trait mesurée**. Le contour est décalé de **kerf / 2** (0,0675 mm pour 0,135).
* **out** : le laser passe à l'extérieur du contour → la pièce garde sa cote. **in** : à l'intérieur. **on** : sur le trait.
* *Inverser le sens pour les trous* (coché par défaut) : pour un trou, « out » décale vers l'intérieur du trou, pour que la pièce soit à la cote partout. Décoché, « out » veut dire « vers l'extérieur géométrique » pour tous les contours.
* Seuls les contours **fermés** reçoivent le kerf ; un trait ouvert est découpé tel quel.
* Les lignes de construction des esquisses sont ignorées. Les textes doivent être convertis en entités.

## Bibliothèque

Fichier `%APPDATA%\LaserRD\materials.json` (ou celui choisi dans l'onglet Configuration), créé à la première ouverture à partir du `materials.json` livré à côté de la DLL. Pour distribuer une bibliothèque commune aux postes élèves : modifier le `materials.json` à côté de la DLL avant l'installation.

```json
{ "Name": "PMMA", "Thickness": 3, "Speed": 20, "Power": 100, "MinPower": 0, "Kerf": 0.135, "KerfSide": "out", "EngraveSpeed": 200, "EngravePower": 15, "EngraveStep": 0.1, "CutPasses": 1, "EngravePasses": 1 }
```

`MinPower` = 0 signifie « égale à Power ». `EngraveSpeed` / `EngravePower` / `EngraveStep` / `CutPasses` absents ou à 0 : 100 mm/s, 15 %, 0,1 mm, 1 passe.

## Compilation (poste Windows avec SolidWorks 2025)

1. Visual Studio 2022 (charge de travail « Développement .NET Desktop » + pack de ciblage **.NET Framework 4.8**).
2. Ouvrir `LaserRD.sln`, configuration **Release | x64**.
3. Si SolidWorks n'est pas dans `C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS`, corriger `SwApiDir` dans `LaserRD.csproj` (dossier `api\redist` contenant `SolidWorks.Interop.sldworks.dll`, `swconst`, `swpublished`).
4. Générer. Résultat : `bin\Release\LaserRD.dll` + `Icons\` + `materials.json`.

## Installation

1. Clic droit sur `installer.bat` → **Exécuter en tant qu'administrateur** (appelle `RegAsm.exe /codebase` 64 bits et débloque les fichiers issus d'un ZIP).
**SolidWorks doit être fermé pour générer la solution** : sinon LaserRD.dll est verrouillé et l'ancienne version reste en place.

2. Lancer SolidWorks : *Outils > Compléments* → « LaserRD » est coché (démarrage automatique).
3. Ouvrir une pièce : onglet **Laser RD** du CommandManager, ou menu *Outils > Laser RD > Export découpe laser (.rd)*.

Ne pas déplacer le dossier après l'installation (`/codebase` enregistre son chemin). Désinstallation : `desinstaller.bat` en administrateur.

Note : la clé « démarrage automatique » est écrite dans le profil de l'utilisateur qui lance `installer.bat`. Pour les autres comptes, cocher « Démarrage » dans *Outils > Compléments*.

## Tracés et calques du fichier .rd

Chaque tracé non vide devient un **calque Ruida** avec sa vitesse, sa puissance, ses passes et sa couleur (palette type RDWorks : bleu, rouge, vert, magenta...). Ordre d'exécution : **toutes les gravures, puis toutes les découpes**, dans l'ordre de la liste (la pièce n'est libérée qu'à la fin). Les entités de chaque tracé sont mémorisées par des *références persistantes* SolidWorks, pour chaque pièce, tant que SolidWorks reste ouvert ; à la réouverture du panneau, la face de projection et le tracé courant sont re-sélectionnés. Une entité supprimée du modèle est signalée dans le compte rendu.

## Contrôleur RDC6442G

Le RDC6442G lit les fichiers .rd brouillés avec la clé **0x88** (valeur par défaut de MeerK40t, dont l'émulateur se présente justement comme une carte RDC6442G). Depuis cette version, seul le premier déplacement est écrit en coordonnées absolues : tous les autres déplacements et traits sont découpés en pas relatifs de 8 mm maximum, comme le font RDWorks et LightBurn. Cela évite des différences d'affichage entre logiciels sur les longues lignes de remplissage.

## Ce qui a été testé, et ce qui ne l'a pas été

**Testé (hors SolidWorks, .NET 8 sous Linux)** : géométrie 2D (assemblage des arêtes, détection des trous, kerf, ordre de découpe), bibliothèque JSON, encodeur .rd. Un fichier test (rectangle 60 × 40 avec un trou Ø10) a été relu sans aucune commande inconnue par le décodeur Ruida de MeerK40t : 133 commandes, vitesse 20 mm/s, puissance 100 %, trou découpé avant le contour extérieur, kerf de 0,0675 mm de chaque côté correct.

**Non testé (pas de SolidWorks disponible pour compiler)** : tout le code qui appelle l'API SolidWorks (`SwAddin.cs`, `LaserPage.cs`, `GeometryExtractor.cs`). La syntaxe C# est vérifiée ; les noms des méthodes de l'API sont écrits d'après la documentation et les modèles d'add-in, mais une erreur de compilation est possible à la première génération (elle se corrige en général en une ligne).

**Points incertains à vérifier sur la machine :**

1. **Format .rd** : propriétaire, non documenté par Ruida. L'encodeur reproduit la structure de MeerK40t (logiciel libre, rétro-ingénierie). Le brouillage, les nombres, les coordonnées et les commandes de découpe sont sûrs ; quelques commandes d'en-tête sont recopiées sans en connaître le rôle exact. **Premier essai : ouvrir le .rd dans RDWorks ou LightBurn**, puis tester sur la machine à faible puissance.
2. **Orientation** : selon le réglage de la machine (origine en haut à droite le plus souvent), la pièce peut sortir tournée ou en miroir. Vérifier d'abord l'aperçu dans RDWorks / RDCAM (il doit être identique à la vue de dessus de SolidWorks) ; si la machine découpe à l'envers, régler l'*Orientation du tracé* dans l'onglet Configuration.
3. **Splines / ellipses d'esquisse** : on suppose que la courbe renvoyée par l'API est en coordonnées d'esquisse (`SketchCurveInSketchSpace` dans `GeometryExtractor.cs`). Si une spline sort décalée, passer ce réglage à `false`. Les lignes et les arcs ne sont pas concernés.
4. Le complément fonctionne sur les **pièces** (pas dans les assemblages).
5. Le soufflage d'air (air assist) est activé dans le fichier.
6. **Origine du cycle** : en « position actuelle » et « origine définie », les coordonnées sont écrites par rapport au point d'ancrage (valeurs négatives possibles). C'est la logique de RDWorks, mais elle n'a pas été vérifiée sur une machine : faire un **Cadre (Frame)** sur le pupitre avant de lancer la découpe.

## Sources

* MeerK40t, module Ruida (`meerk40t/ruida/rdjob.py`, licence MIT) : https://github.com/meerk40t/meerk40t
* Rétro-ingénierie du protocole Ruida (edhv / jnweiger, « ruida-laser ») : https://github.com/jnweiger/ruida-laser
