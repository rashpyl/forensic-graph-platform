"""Event-link prediction: suggest that two events belong together although they share no person.

Modules:

* :mod:`fgml.events.data` — events, participations, recorded event links and the
  generator's event chains and decoys;
* :mod:`fgml.events.candidates` — which pairs of events are compared at all;
* :mod:`fgml.events.features` — what the model knows about a pair;
* :mod:`fgml.events.model` — logistic regression, cross-fitting and explanations;
* :mod:`fgml.events.evaluation` — positives, baselines and metrics.
"""
