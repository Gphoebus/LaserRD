# LaserRD – Complément SolidWorks 2025 : export de découpe laser Ruida (.rd)

*Phoebus du F.L.A.L.* — version **1.0.0.11** (affichée en bas de l'onglet Configuration ; le dernier chiffre augmente à chaque livraison).

**Aide complète** : `Aide\LaserRD_aide.html` (copiée dans `bin\Release\Aide\`), ouverte par le bouton *Aide : mode d'emploi de LaserRD* de l'onglet Configuration.

## Ce que fait le complément

Depuis la version 1.0.0.4, LaserRD a **son propre onglet dans le volet de gauche** de chaque pièce (à côté de FeatureManager, PropertyManager, ConfigurationManager, DisplayManager ; icône Laser RD), avec trois onglets (Travail, Bibliothèque, Configuration). L'onglet est créé automatiquement à l'ouverture de chaque pièce dans le volet principal `swFeatMgrPaneBottom` : fenêtre Windows Forms placée par `IModelViewManager.CreateFeatureMgrWindowFromHandlex64` (icône BMP 18 × 18), le clavier étant redirigé vers l'onglet par un crochet `WH_GETMESSAGE` pour que SolidWorks n'interprète pas les touches comme ses raccourcis ; repli : contrôle ActiveX `CreateFeatureMgrControl3`. La version 1.0.0.3 (onglet dans le volet des tâches, à droite) est conservée à part, dans le dossier `LaserRD_1.0.0.3` (hors dépôt). On sélectionne dans le modèle, puis on clique **Prendre la sélection** (ou *Ajouter*) dans le volet ; *Montrer* resélectionne les entités mémorisées (références persistantes SolidWorks). L'ancien panneau PropertyManager (versions 1.0.0.2 et antérieures) a été retiré en 1.0.0.11 : il reste dans l'historique Git et dans `LaserRD_1.0.0.3`. Le détail des champs est dans l'aide HTML.

**Onglet « Travail »**

| Zone | Contenu |
|---|---|
| Projection | **Face ou plan de projection** (face plane de la plaque, ou plan de référence comme le Plan de dessus). |
| Tracés (calques) | Liste **toujours visible** des tracés (une ligne par tracé : n°, nom, type, vitesse, puissance, entités, couleur), comme les calques de RDWorks ; un clic choisit le tracé. Pour le tracé courant : type de travail **Découpe** ou **Gravure**, zone **Contours / surfaces du tracé**, nom. Boutons *Ajouter un tracé*, *Renommer le tracé*, *Supprimer le tracé*. Changer de tracé dans la liste range les entités et paramètres du tracé quitté et affiche ceux du tracé choisi. Au départ : deux tracés « Gravure » et « Découpe ». Si aucun tracé n'a d'entité, le contour de la face de projection est découpé. |
| Matériau | Liste déroulante de la bibliothèque : remplit les conditions de découpe et de gravure **du tracé courant** (chaque tracé garde ses propres paramètres, modifiables ensuite). |
| Conditions de découpe | Vitesse (mm/s), puissance max et min (%), kerf (mm), sens **out / in / on**, *Inverser le sens pour les trous*, **nombre de passes** (1 par défaut). |
| Conditions de gravure | Vitesse (mm/s), puissance (%), **pas entre les lignes** (mm), **nombre de passes** (1 par défaut), *Graver aussi le contour des surfaces*. |
| Programme .rd | Rappel du contrôleur et de l'orientation (réglés dans l'onglet Configuration), option **Enregistrer aussi le .svg**, dossier et nom du fichier, *Ouvrir le dossier*, bouton **Enregistrer le programme .rd...** (compte rendu affiché ensuite). |

**Onglet « Bibliothèque »** (éditeur complet, en 3 étapes) : **1. Choisir un matériau** (liste + boutons *Nouveau*, *Dupliquer*, *Supprimer* : un 2e clic dans les 5 s confirme la suppression) ; **2. Caractéristiques** (nom, épaisseur ; découpe : vitesse, puissance max/min, kerf, côté, passes ; gravure : vitesse, puissance, pas, passes) ; **3. Enregistrer** (bouton principal, avec l'état « ● Modifications non enregistrées » / « ✓ Enregistré »), plus *Copier l'onglet Travail* et *Fichier JSON*.

**Onglet « Configuration »** (enregistré **automatiquement** dans `%APPDATA%\LaserRD\config.json` à chaque modification ; boutons *Ouvrir le dossier* et *Valeurs d'usine*, ce dernier confirmé par un 2e clic). Les chemins se choisissent avec les boutons *Parcourir…* / *Choisir…* (fenêtres Windows) ou se collent dans le champ. Sous chaque chemin, une ligne indique s'il est valide.

| Réglage | Rôle |
|---|---|
| Contrôleur | **RDC6442G** par défaut (codage .rd avec la clé 0x88, commune aux RDC644x). |
| Dossier d'enregistrement des .rd | Dossier proposé dans l'onglet Travail (vide = dossier de la pièce). Ex. `E:\` pour la clé USB. |
| Fichier bibliothèque | Chemin du `materials.json` (vide = `%APPDATA%\LaserRD\materials.json`). Un dossier réseau donne la même bibliothèque à tous les postes. Si le fichier n'existe pas, la bibliothèque actuelle y est copiée. |
| Orientation du tracé | **Standard (comme RDWorks)** par défaut : le fichier est écrit vu de dessus, X vers la droite, Y vers le bas ; c'est le contrôleur qui tient compte du coin du zéro machine. Miroir gauche/droite, miroir haut/bas ou rotation 180° ne servent qu'à corriger une machine qui découperait à l'envers. |
| Démarrage du cycle | Déplacé ici depuis l'onglet Travail : position actuelle / origine définie / zéro machine, et grille 3 × 3 « point de la pièce sous la tête ». Mémorisé. |
| Zone de travail | Courses X / Y en mm (par défaut 500 × 300) ; si renseignées, le compte rendu prévient quand le travail dépasse. 0 = pas de contrôle. |

La zone **Gravure** accepte des **faces** (surface remplie de lignes horizontales aller-retour, espacées du *pas*) et des **arêtes / esquisses** (trait gravé). Algorithme de remplissage : 1) on essaie les contours exacts de la face (arêtes discrétisées, raboutées) et on hachure en pair-impair ; 2) si un contour ne se referme pas (face complexe, courbe...), on utilise le **maillage de la face** calculé par SolidWorks : chaque triangle projeté coupé par une ligne de balayage donne un intervalle, la réunion des intervalles donne les segments à graver. Cela marche pour n'importe quelle surface (plane, courbe, bords en splines, trous, îlots). Les lignes sont écrites en vectoriel (le mode balayage natif Ruida n'est pas documenté de façon fiable).

La zone **Découpe** accepte des **faces** et/ou des **arêtes** (et des esquisses). Extraction des arêtes d'une face : on lit ses boucles (`ILoop2` : extérieure + trous) ; une arête commune à deux faces sélectionnées est supprimée (on ne découpe que le bord de leur réunion) ; une arête sélectionnée en plus de sa face n'est prise qu'une fois (comparaison `ISldWorks.IsSame`) ; une face plane perpendiculaire au plan de projection est ignorée avec un avertissement ; les arêtes projetées en un point sont écartées. Les morceaux sont ensuite raboutés, trous détectés et kerf appliqué comme pour des arêtes. Pour découper la face du dessus en la sélectionnant dans un tracé, prendre le **Plan de dessus** comme projection (une face ne peut pas être dans deux zones).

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
3. Ouvrir une pièce : onglet **Laser RD** du volet de gauche (à côté de l'arbre de création), ou onglet **Laser RD** du CommandManager, ou menu *Outils > Laser RD > Export découpe laser (.rd)*. L'onglet est un contrôle COM (`LaserRD.LaserPane`) enregistré par `installer.bat` : relancer `installer.bat` après chaque génération.

Ne pas déplacer le dossier après l'installation (`/codebase` enregistre son chemin). Désinstallation : `desinstaller.bat` en administrateur.

Note : la clé « démarrage automatique » est écrite dans le profil de l'utilisateur qui lance `installer.bat`. Pour les autres comptes, cocher « Démarrage » dans *Outils > Compléments*.

## Installation sur un autre poste (SolidWorks 2020 à 2025, sans Visual Studio)

Le dossier **`LaserRD_Installateur_1.0.0.11`** (à côté du dossier LaserRD, hors dépôt Git) est prêt à copier ou à zipper. La DLL y est **déjà compilée contre l'API de SolidWorks 2020** (interop 28.5) : elle fonctionne de SolidWorks 2020 à 2025, car l'API ne retire jamais de fonctions et `Bootstrap` redirige vers les DLL d'interop chargées par SolidWorks. Tout le code a été vérifié en compilant contre les DLL 2020 (aucune fonction plus récente n'est utilisée).

Contenu : `install.bat`, `desinstaller.bat`, `LISEZMOI_INSTALLATION.txt`, `Fichiers\` (LaserRD.dll, SolidWorks.Interop.sldworks / swconst / swpublished 2020, redistribuables selon `api\redist\redist.txt`, Icons, Aide, materials.json).

Sur le poste du collègue :
1. Copier le dossier (ou décompresser le ZIP) n'importe où, par ex. sur le Bureau.
2. Fermer SolidWorks.
3. Clic droit sur **`install.bat`** → *Exécuter en tant qu'administrateur*. Le script vérifie les droits, affiche les versions de SolidWorks installées (registre `HKLM\SOFTWARE\SolidWorks\SOLIDWORKS 20xx\Setup`), vérifie .NET Framework 4.8, copie les fichiers dans **`C:\Program Files\LaserRD`**, les débloque, puis les enregistre avec le `RegAsm.exe /codebase` 64 bits (déclaration du complément dans `HKLM\SOFTWARE\SolidWorks\Addins` et démarrage automatique).
4. Lancer SolidWorks, ouvrir une pièce : onglet **Laser RD** dans le volet de gauche.

Le dossier copié peut ensuite être supprimé (l'installation ne dépend que de `C:\Program Files\LaserRD`). Désinstallation : **`desinstaller.bat`** en administrateur (les réglages et la bibliothèque de `%APPDATA%\LaserRD` sont conservés).

Refaire le paquet après une évolution : compiler en Release x64 avec les DLL 2020 (`msbuild LaserRD.csproj /p:Configuration=Release /p:Platform=x64 /p:SwApiDir="D:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist"`), puis remplacer `Fichiers\LaserRD.dll`, `Aide\` et les numéros de version des scripts.

## Débordement en X / Y (version 1.0.0.9)

Avec le démarrage « position actuelle » ou « origine définie », la pièce est placée par rapport à la tête selon la case de la grille 3 × 3. Le zéro machine de l'atelier est **en haut à gauche** (X vers la droite, Y vers l'avant) : avec l'ancienne case par défaut « haut droite », la pièce partait à gauche de la tête, hors de la machine si la tête était au zéro (débordement en X). Depuis la 1.0.0.9, la case par défaut est **haut gauche** (une ancienne configuration réglée sur « haut droite » est convertie une fois), et le compte rendu indique jusqu'où la pièce va de chaque côté de la tête.

**Correction 1.0.0.10 (cause réelle du débordement)** : comparaison octet par octet avec un `carre_rdcam.rd` produit par RDCAM pour le même carré. L'en-tête de LaserRD écrivait la boîte englobante avec les X inversés (`E7 03` / `E7 50` = X maxi, `E7 07` / `E7 51` = X mini, convention de MeerK40t dont le repère X est retourné) : la machine voyait une largeur négative et refusait le travail (débordement X). L'en-tête suit maintenant RDCAM : `E7 03`/`E7 50` = (X mini, Y mini), `E7 07`/`E7 51` = (X maxi, Y maxi), `E7 37` et `E7 08` = largeur et hauteur du travail (au lieu de valeurs « magiques »), pas de `E6 01`/`F0` en démarrage relatif, `EB` (fin de tableau) avant la fin du fichier.

## Nettoyage 1.0.0.11 (d'après le graphe graphify du 16/12/2026)

- Ancien panneau PropertyManager retiré : `LaserPage.cs` (1 923 lignes), commande *Ancien panneau*, contrôles `ButtonBar` / `FolderTree` de `HostedControls.cs` (il ne reste que la classe `Ui`) et icônes `tab_*.bmp`. Version et chemin de l'aide : classe `AppInfo` (`Bootstrap.cs`).
- Code mort retiré : réglage `OriginCorner` / `MachineCorner` (remplacé par « Orientation »), `RuidaWriter.ToMachine`. Une ancienne ligne `OriginCorner` de `config.json` est simplement ignorée.

## Tracés et calques du fichier .rd

Chaque tracé non vide devient un **calque Ruida** avec sa vitesse, sa puissance, ses passes et sa couleur (palette type RDWorks : bleu, rouge, vert, magenta...). Ordre d'exécution : **toutes les gravures, puis toutes les découpes**, dans l'ordre de la liste (la pièce n'est libérée qu'à la fin). Les entités de chaque tracé sont mémorisées par des *références persistantes* SolidWorks, pour chaque pièce, tant que SolidWorks reste ouvert ; à la réouverture du panneau, la face de projection et le tracé courant sont re-sélectionnés. Une entité supprimée du modèle est signalée dans le compte rendu.

## Contrôleur RDC6442G

Le RDC6442G lit les fichiers .rd brouillés avec la clé **0x88** (valeur par défaut de MeerK40t, dont l'émulateur se présente justement comme une carte RDC6442G). Depuis cette version, seul le premier déplacement est écrit en coordonnées absolues : tous les autres déplacements et traits sont découpés en pas relatifs de 8 mm maximum, comme le font RDWorks et LightBurn. Cela évite des différences d'affichage entre logiciels sur les longues lignes de remplissage.

## Ce qui a été testé, et ce qui ne l'a pas été

**Testé (hors SolidWorks, .NET 8 sous Linux)** : géométrie 2D (assemblage des arêtes, détection des trous, kerf, ordre de découpe), bibliothèque JSON, encodeur .rd. Un fichier test (rectangle 60 × 40 avec un trou Ø10) a été relu sans aucune commande inconnue par le décodeur Ruida de MeerK40t : 133 commandes, vitesse 20 mm/s, puissance 100 %, trou découpé avant le contour extérieur, kerf de 0,0675 mm de chaque côté correct.

**Non testé (pas de SolidWorks disponible pour compiler)** : tout le code qui appelle l'API SolidWorks (`SwAddin.cs`, `TaskPane\LaserPane.cs`, `TaskPane\LaserJob.cs`, `GeometryExtractor.cs`). La syntaxe C# est vérifiée ; les noms des méthodes de l'API sont écrits d'après la documentation et les modèles d'add-in, mais une erreur de compilation est possible à la première génération (elle se corrige en général en une ligne).

**Points incertains à vérifier sur la machine :**

1. **Format .rd** : propriétaire, non documenté par Ruida. L'encodeur reproduit la structure de MeerK40t (logiciel libre, rétro-ingénierie). Le brouillage, les nombres, les coordonnées et les commandes de découpe sont sûrs ; quelques commandes d'en-tête sont recopiées sans en connaître le rôle exact. **Premier essai : ouvrir le .rd dans RDWorks ou LightBurn**, puis tester sur la machine à faible puissance.
2. **Orientation** : selon le réglage de la machine (zéro machine **en haut à gauche** sur la machine de l'atelier, vérifié le 15/12/2026), la pièce peut sortir tournée ou en miroir. Vérifier d'abord l'aperçu dans RDWorks / RDCAM (il doit être identique à la vue de dessus de SolidWorks) ; si la machine découpe à l'envers, régler l'*Orientation du tracé* dans l'onglet Configuration.
3. **Splines / ellipses d'esquisse** : on suppose que la courbe renvoyée par l'API est en coordonnées d'esquisse (`SketchCurveInSketchSpace` dans `GeometryExtractor.cs`). Si une spline sort décalée, passer ce réglage à `false`. Les lignes et les arcs ne sont pas concernés.
4. Le complément fonctionne sur les **pièces** (pas dans les assemblages).
5. Le soufflage d'air (air assist) est activé dans le fichier.
6. **Origine du cycle** : en « position actuelle » et « origine définie », les coordonnées sont écrites par rapport au point d'ancrage (valeurs négatives possibles). C'est la logique de RDWorks, mais elle n'a pas été vérifiée sur une machine : faire un **Cadre (Frame)** sur le pupitre avant de lancer la découpe.

## Sources

* MeerK40t, module Ruida (`meerk40t/ruida/rdjob.py`, licence MIT) : https://github.com/meerk40t/meerk40t
* Rétro-ingénierie du protocole Ruida (edhv / jnweiger, « ruida-laser ») : https://github.com/jnweiger/ruida-laser
