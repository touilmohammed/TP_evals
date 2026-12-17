# Prompts des évaluateurs de Phoenix

`hallucination.md` et `correctness.md` sont copiés sans modification depuis [Arize Phoenix](https://github.com/Arize-ai/phoenix/tree/b8052955ea2870cf8a87112b5476c21a510b4fd1/prompts/classification_evaluator_configs) (copyright Arize AI, licence Elastic 2.0, voir [LICENSE.txt](LICENSE.txt)).

Notre code remplace `{{input}}` et `{{output}}`, puis ajoute une consigne de format JSON dans un second message. La bibliothèque Python de Phoenix obtient ce format autrement, par la sortie structurée du modèle.
