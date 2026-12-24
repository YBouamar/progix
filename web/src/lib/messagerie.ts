/** Conversation affichée en ce moment dans cette fenêtre : la cloche n'en donne pas d'avis. */
let ouverte: string | null = null;

export const signalerConversation = (id: string | null) => { ouverte = id; };

/** Vrai si l'avis mène à la conversation déjà sous les yeux. */
export const avisALEcran = (lien: string) => ouverte !== null && document.visibilityState === "visible" && lien === `/messagerie?c=${ouverte}`;
