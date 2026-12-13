import { redirect } from "next/navigation";

/** Le tableau de bord est la page d'accueil : l'ancienne adresse y renvoie. */
export default function TableauDeBord() {
  redirect("/");
}
