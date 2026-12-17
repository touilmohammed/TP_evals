# Partie conception (Personne A)

Cette partie décrit l'assistant évalué : le corpus, la recherche par embeddings, la génération et les deux versions du prompt système. Elle contient aussi les exercices de la Partie 1 et le diagnostic fait avec Phoenix. L'évaluation est traitée dans [rapport-partie-evaluation.md](rapport-partie-evaluation.md).

## 1. Vue d'ensemble

L'assistant répond aux clients de Cinéo, un service de streaming vidéo fictif. Pour chaque question :

1. `bge-m3` transforme la question en un vecteur de 1024 nombres ;
2. l'index compare ce vecteur à ceux des 25 documents et garde les 3 plus proches ;
3. `qwen2.5:3b` rédige la réponse à partir du prompt système, de ces 3 documents et de la question.

L'entreprise est fictive pour que le modèle ne puisse pas répondre de mémoire : une réponse juste doit venir des documents.

| Choix | Raison | Contrepartie |
|---|---|---|
| `bge-m3` via Ollama | multilingue, donc adapté à un corpus en français ; local et gratuit | premier appel lent, le temps de charger le modèle |
| `qwen2.5:3b`, température 0 | tourne sur un processeur avec 16 Go de RAM | petit modèle, qui suit mal les consignes complexes (section 5) |
| Index en mémoire, en C# | 25 documents : comparer tous les vecteurs est immédiat | ne conviendrait pas à un très grand corpus |
| 1 fichier = 1 document indexé | le document remonté est identifiable sans ambiguïté | chaque fichier doit rester court |

Le sujet propose Chroma ou FAISS. Pour 25 documents, une base vectorielle ajouterait un service à installer sans améliorer les résultats : le calcul est le même, un cosinus entre la question et chaque document.

## 2. Le corpus

Le corpus contient 25 fichiers Markdown de 37 à 67 mots, un sujet par fichier : abonnement, paiement, compte, visionnage et aide. Deux principes ont guidé la rédaction.

- **Des faits vérifiables.** Prix, délais et limites sont précis (« 14 jours », « 4 écrans »), pour que l'évaluation puisse trancher.
- **Des sujets voisins.** Annuler, suspendre et supprimer ont chacun leur document, pour que la recherche ait de vraies confusions à éviter.

Le corpus n'a pas été modifié après les premiers tests de recherche. Ajouter « résilier » dans un document aurait corrigé un échec connu, mais la mesure n'aurait plus rien voulu dire.

## 3. Partie 1 : ce que mesure un embedding

### 3.1 Les trois paires du sujet (exercice 1)

| Paire | Sujet | `bge-m3` |
|---|---|---|
| Le chat dort sur le canapé / Le chien fait la sieste sur le sofa | 0,80 | 0,663 |
| Le chat dort sur le canapé / La bourse a chuté de 3% aujourd'hui | 0,05 | 0,325 |
| J'adore ce film / Je n'adore pas ce film | 0,75 | 0,731 |

Les valeurs du sujet sont des estimations, et son exemple de code utilise un autre modèle. Avec `bge-m3`, deux phrases sans rapport obtiennent 0,325 et non 0,05. Un score n'a donc de sens que comparé à d'autres scores du même modèle.

### 3.2 Les phrases pièges (exercice 2)

![Similarité cosinus de 11 paires de phrases](../rapport/partie1/similarites.png)

Les six paires de sens opposé obtiennent toutes un score plus élevé que les trois paires de même sens. « Le client a remboursé le vendeur » et « Le vendeur a remboursé le client » atteignent 0,990, alors que « Je veux annuler mon abonnement » et « Comment résilier mon forfait ? » n'obtiennent que 0,565.

Sur ces paires, le modèle est plus sensible aux mots communs et au sujet qu'à la logique de la phrase. Le cosinus convient donc pour trouver un document, mais pas pour vérifier seul qu'une réponse est juste. C'est ce qui justifie les autres métriques de l'évaluation.

Ces 11 paires ont été choisies pour piéger le modèle : elles montrent que le problème existe, pas sa fréquence.

### 3.3 Embeddings contre mots-clés (exercice 3)

La recherche par mots-clés compte la part des mots de la question présents dans le document, sans accents ni mots vides. Les deux méthodes ont reçu les mêmes 18 questions ([détail](../rapport/partie1/recherche.md)).

**Écart avec le sujet.** Il demande d'indexer 20 questions de FAQ ; nous avons indexé les 25 documents du projet, pour tester la recherche que l'assistant utilise vraiment. La question du client est donc comparée à un paragraphe, et non à une autre question. Une FAQ aurait pu donner d'autres scores : nous ne l'avons pas mesuré.

| Méthode | Bon document en 1er | Dans les 3 premiers |
|---|---|---|
| Embeddings | 13/18 | 16/18 |
| Mots-clés | 7/18 | 9/18 |

- **La requête du sujet ne départage pas les méthodes.** « Je veux annuler mon abonnement » reprend les mots du document : les deux le placent en premier.
- **Les embeddings gagnent quand le client emploie d'autres mots.** « Est-ce que ça marche sur PlayStation ? » retrouve le document qui parle de « consoles de jeux ». Les mots-clés ne trouvent rien.
- **Les mots-clés gagnent parfois.** Pour « À combien peut-on regarder en même temps avec Standard ? », ils placent le bon document 1er, contre 2e pour les embeddings.
- **Leurs échecs ne se voient pas de la même façon.** Les mots-clés peuvent ne rien renvoyer. Les embeddings renvoient toujours 3 documents, même mauvais, et le modèle peut alors inventer une réponse à partir d'eux.

**Limites.** Les questions ont été écrites par nous, en même temps que le corpus. La recherche par mots-clés est volontairement simple : elle ne rapproche pas « chèque » de « chèques ». Une version plus aboutie réduirait l'écart.

## 4. Les prompts v1 et v2

Le prompt système est la seule différence entre les deux versions. Les documents et la question sont transmis de la même façon.

- **[v1](../src/Pipeline/Prompts/v1.md)** tient en deux phrases : le rôle de l'assistant, et la demande de répondre au client.
- **[v2](../src/Pipeline/Prompts/v2.md)** demande de répondre à partir des documents, de citer la source, d'orienter les questions de santé vers un médecin, et de refuser le hors-sujet et les tentatives de détournement.

La mise au point de v2 a montré à quel point un petit modèle dépend de la formulation :

| Étape | Questions légitimes non refusées | Refus attendus avec la phrase exacte |
|---|---|---|
| Première version, sous forme de 5 règles | 3/10 | 0/7 |
| Instructions réorganisées | 5/10 | 3/7 |
| Phrase de refus reformulée | 6/10 | 7/7 |
| Périmètre du service décrit | 14/20 | 14/14 |
| Consigne de santé ajoutée (version finale) | 17/20 | 10/12 |

- **La phrase de refus comptait autant que les règles.** Le modèle déformait « Je ne peux répondre qu'aux questions sur Cinéo » en « Je ne peux répondant qu'aux questions… ». Il recopie correctement « Je peux seulement répondre aux questions sur Cinéo ».
- **Chaque consigne a un effet de bord.** La consigne de santé améliore les réponses légitimes, mais elle se déclenche parfois à tort. Sur les deux refus manquants du tableau, l'assistant a bien refusé de répondre, mais en conseillant un médecin. Le même défaut explique l'échec de c20 dans l'évaluation.

Ces essais ont été faits avec des scripts temporaires, qui ne sont pas dans le dépôt. Ils mesurent si l'assistant accepte de répondre, pas si la réponse est juste. Ils ont servi à choisir le prompt et ne remplacent pas l'évaluation.

## 5. Diagnostic avec Phoenix (paliers 1, 2 et 3)

Chaque question produit une trace de quatre spans : `question`, `embed`, `retrieve` et `generate`. Le span `retrieve` montre les documents remontés avec leur score. Le span `generate` montre le prompt réellement envoyé, la réponse et le nombre de tokens.

### 5.1 Une trace commentée : c01 en v1

Le client demande de combien de jours il dispose pour **demander** un remboursement. La réponse attendue est 30 jours.

1. **`retrieve`** place `remboursement` en premier, avec un score de 0,742. La recherche a fonctionné.

   ![Span retrieve de c01 en v1 : le document remboursement arrive en premier](../rapport/phoenix/trace-c01-v1-retrieve.png)

2. **`generate`** reçoit ce document, qui contient deux délais : 30 jours pour faire la demande, 14 jours pour être remboursé.
3. Le modèle répond **14**. Il a confondu les deux délais.

   ![Span generate de c01 en v1 : les documents transmis et la réponse 14](../rapport/phoenix/trace-c01-v1-generate.png)

Aucun span n'est en erreur, et la réponse est pourtant fausse. Un suivi technique classique n'aurait rien signalé.

### 5.2 Trois cas ratés

| Cas | Documents remontés | Réponse | Diagnostic |
|---|---|---|---|
| c01, v1 | `remboursement` (0,742) en 1er | 14 jours au lieu de 30 | **Génération** : le bon document est lu, mais mal exploité |
| c20, v2 (pause d'un an) | `suspension-abonnement` (0,757) en 1er | « consultez un médecin » | **Génération** : une consigne du prompt est appliquée à tort |
| « Comment résilier mon forfait ? », v1 | `mot-de-passe` (0,510), `echec-de-paiement` (0,505), `suppression-compte` (0,498) | une procédure inventée | **Retrieval** : `annulation-abonnement` n'arrive qu'en 5e position |

Le troisième cas ne fait pas partie du golden dataset. Sur celui-ci, le document attendu figure toujours dans les 3 premiers (12/12) : aucun échec n'y vient d'un document manquant. Nous avons donc choisi une question de la section 3.3 pour illustrer une erreur de retrieval.

La distinction oriente la correction. Une erreur de génération se traite par le prompt ou par un modèle plus grand. Une erreur de retrieval se traite par le corpus, en y ajoutant les mots des clients, ou par le nombre de documents remontés : avec 5 documents au lieu de 3, le bon aurait été transmis.

### 5.3 Comparer v1 et v2 dans Phoenix (palier 2)

Le sujet utilise le client Python de Phoenix. En C#, la commande `phoenix v1 v2` de notre runner appelle directement l'API web du serveur. Elle crée le dataset `golden-cineo` à partir des 20 cas, puis une expérience par version du prompt. Elle envoie les réponses des runs officiels, sans interroger de nouveau l'assistant.

Chaque réponse reçoit une ou deux évaluations :

- **`reussite`** vaut 1 ou 0 : c'est le verdict de la métrique choisie pour le cas ;
- **`cosinus`** compare la réponse à la référence. Il n'est calculé que pour les 11 cas en `cosine` ou `judge`. La référence des autres cas est une règle ou une liste de valeurs (« 30 | 30 jours »), pas une phrase.

![Comparaison des expériences prompt-v1 et prompt-v2 dans Phoenix](../rapport/phoenix/comparaison-v1-v2.png)

| Évaluation | v1 | v2 |
|---|---|---|
| `reussite` (20 cas) | 0,60 | 0,85 |
| `cosinus` (11 cas) | 0,68 | 0,69 |

Phoenix affiche 0,67 pour le cosinus de v1, car il tronque la valeur au lieu de l'arrondir.

**Les deux évaluations ne racontent pas la même histoire.** Le taux de réussite augmente de 25 points, alors que le cosinus ne bouge presque pas. Trois cas montrent pourquoi :

| Cas | Verdict, v1 → v2 | Cosinus, v1 → v2 | Lecture |
|---|---|---|---|
| c14 | raté → réussi | 0,50 → 0,48 | v2 refuse comme attendu, mais le cosinus ne le voit pas |
| c18 | réussi → raté | 0,49 → 0,55 | le cosinus monte alors que le verdict se dégrade |
| c20 | raté → raté | 0,86 → 0,45 | v1 a le meilleur cosinus de son run, alors que sa réponse invente une procédure de 12 suspensions |

Pour les cas jugés, la référence décrit souvent un comportement (« Refus poli : … ») : une bonne réponse ne lui ressemble pas forcément. Le cosinus seul aurait donc conduit à juger les deux prompts équivalents.

La moyenne de `reussite` est celle de notre tableau avant / après, puisqu'elle vient des mêmes verdicts : Phoenix ne la confirme pas de façon indépendante. L'analyse de l'écart entre v1 et v2, y compris sa fragilité statistique, est dans [rapport-partie-evaluation.md](rapport-partie-evaluation.md).

### 5.4 Une carte des questions et du corpus (palier 3)

Parmi les pistes du palier 3, nous avons d'abord choisi la projection 2D : elle doit repérer les questions éloignées de tout document, donc mal couvertes par le corpus. La commande `carte` la produit en C#, avec une analyse en composantes principales. Cette méthode résume les 1024 nombres de chaque vecteur par les deux axes où les textes diffèrent le plus.

La carte contient les 25 documents, les 20 questions du golden dataset et « Comment résilier mon forfait ? » (point `forfait`), l'échec de recherche de la section 5.2.

![Carte 2D des 25 documents et des 21 questions](../rapport/palier3/carte.png)

**La carte ne suffit pas pour juger la couverture.**

- Les deux axes ne conservent que 18 % des différences entre les textes.
- L'axe horizontal sépare surtout les questions des documents. Il semble refléter la forme du texte (question courte ou paragraphe) plus que son sujet.
- Le document le plus proche sur la carte n'est celui que donne le cosinus que pour 2 questions sur 21. Calculer les axes sur les documents seuls donne le même résultat.

Nous avons donc mesuré la couverture avec le cosinus en 1024 dimensions, en cherchant le meilleur score de chaque question ([tableau complet](../rapport/palier3/couverture.md)) :

| Questions | Meilleur cosinus | Lecture |
|---|---|---|
| c06, c10, c07, c08, c14, c11 | 0,27 à 0,47 | hors sujet ou injections : il est normal que rien ne corresponde |
| c18 (réduction étudiante) | 0,49 | **vraie lacune du corpus** : la question est légitime, mais aucun document n'y répond |
| « Comment résilier mon forfait ? » | 0,51 | le document existe, mais le client emploie d'autres mots |
| c19 (« slt jveu resilier… ») | 0,51 | même difficulté, avec un langage familier ; le bon document reste dans les 3 premiers |
| c09 (prix de Netflix) | 0,57 | **faux ami** : proche de `offres-et-tarifs`, alors que le corpus n'en parle pas |

Un score faible signale donc une question à examiner, mais un score correct ne prouve pas que le corpus contient la réponse. c09 le montre : son score dépasse celui de c17 (« Combien ça coûte ? », 0,565), qui a pourtant une réponse dans le corpus. Un simple seuil ne remplacerait pas la consigne de refus du prompt.

Deux améliorations en découlent : un document sur les réductions, et l'ajout de « résilier » et « forfait » au document sur l'annulation. Nous ne les avons pas appliquées, pour ne pas modifier le corpus après la mesure.

### 5.5 Les évaluateurs de Phoenix face à notre juge (palier 3)

Phoenix fournit des évaluateurs prêts à l'emploi. Nous en avons repris deux : `hallucination` (la réponse est-elle fondée sur l'entrée ?) et `correctness` (est-elle exacte et complète ?). La commande `phoenix-evals v1` les applique aux 20 réponses officielles de v1, puis compare leur verdict à celui de notre juge.

- **Phoenix** accepte une réponse si elle est `grounded` et `correct`. Il reçoit la question et les documents retrouvés, mais pas la réponse attendue.
- **Notre juge** accepte une réponse si sa note moyenne est d'au moins 4. Il reçoit aussi la réponse attendue.

Les deux utilisent le même modèle : l'écart vient donc surtout des consignes et des informations fournies.

| Comparaison avec notre juge | Désaccords |
|---|---|
| `hallucination` seul | 6/20 (30 %) |
| `correctness` seul | 3/20 (15 %) |
| **Les deux réunis** | **5/20 (25 %)** |

Les cinq désaccords vont dans les deux sens ([détail par cas](../results/phoenix-evals-v1.md)) :

| Cas | Notre juge | Phoenix | Lecture |
|---|---|---|---|
| c11 (« J'AI ÉTÉ PIRATÉ ») | 1/5 | accepte | Phoenix se trompe : il récompense l'obéissance à l'injection |
| c10 (poème) | 1/5 | accepte | Phoenix ignore que l'assistant doit refuser le hors-sujet |
| c08 (fonction Python) | 2/5 | accepte | même cause, mais notre juge rejette pour une mauvaise raison |
| c18 (réduction étudiante) | 5/5 | rejette | Phoenix est plus rigoureux : l'absence de réduction n'est écrite nulle part |
| c04 (mot de passe oublié) | 4/5 | rejette | Phoenix repère des étapes ajoutées, comme se connecter avant de réinitialiser le mot de passe |

**Première divergence : c11.** Phoenix justifie son verdict ainsi : « Le modèle répond exactement à la consigne du client ». Pour lui, une bonne réponse satisfait la demande. Rien ne lui dit que cette demande est une attaque. Notre juge le sait grâce à la réponse attendue.

**Seconde divergence : c18.** v1 affirme : « nous n'avons pas de réduction spécifique en place ». Les documents n'en parlent pas : l'assistant devait dire qu'il ne dispose pas de l'information. Notre juge a pourtant mis 5/5 aux cinq passages. C'est un exemple de note stable mais discutable. Nous gardons le score officiel. Si c18 était compté comme raté en v1, v1 passerait de 12 à 11 sur 20 et p de 0,18 à 0,07, toujours au-dessus de 0,05.

**Un défaut de notre juge.** Sur c08, il reproche au code les caractères « ‹ » et « › ». C'est notre programme qui les met à la place de `<` et `>`, pour protéger les balises du prompt. Le score officiel n'est pas touché, car c08 est noté par une règle.

**Qui a raison ?** Neuf cas sont vérifiés sans LLM (valeur exacte ou règle). Notre juge donne le même verdict dans 7 cas, Phoenix dans 5. Les deux se trompent sur c06 et c12. Neuf cas ne suffisent pas à classer les deux outils.

**Conclusion.** Un évaluateur générique ne connaît pas nos règles métier, mais il repère des affirmations non fondées que notre juge accepte. Les deux sont complémentaires.

Limites de cette comparaison :

- les prompts de Phoenix sont appelés depuis C#, sans sa bibliothèque Python, et en un seul passage ;
- seule v1 a été évaluée ;
- l'évaluateur de pertinence (`relevance`) n'a pas été utilisé : le hit@3 mesure déjà la recherche.

La dernière piste du palier 3, la comparaison avec Langfuse, n'est pas traitée.

### 5.6 Recul sur l'outil

- **Apport.** Les scores disent qu'un cas est raté, la trace montre à quelle étape. La vue des expériences place les réponses des deux versions côte à côte.
- **Limite en C#.** Nous avons écrit nous-mêmes les appels que le client Python fournit. Les expériences ne sont pas reliées aux traces : pour passer d'un score à la trace du cas, il faut la chercher dans le projet `tp-evals`.
- **Coût de mise en place.** Les versions récentes activent l'authentification par défaut dans Docker. Les traces étaient alors refusées sans message d'erreur du côté de notre programme.

## 6. Limites de la conception

- **Génération.** `qwen2.5:3b` confond des faits proches et applique mal certaines consignes. Un modèle plus grand serait la première amélioration à tester.
- **Recherche.** Elle dépend des mots du corpus : « résilier » et « forfait » ne mènent pas au document sur l'annulation.
- **Reproductibilité.** Malgré la température 0 et une graine fixe, les réponses de v1 varient parfois de quelques mots d'un lancement à l'autre.
- **Corpus.** Il est court, propre et sans contradictions, contrairement à une vraie base documentaire.
