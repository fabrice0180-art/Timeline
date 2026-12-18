using System.Collections.Generic;
using Avalonia.Media;
using Timeline.Models;

namespace Timeline.Services;

/// <summary>Exemples affichés tant qu'aucun compte n'est ajouté (boîte « Démonstration »).</summary>
public static class DemoData
{
    private static readonly IBrush Demo = new SolidColorBrush(Color.Parse("#0E7C86"));

    public static List<Folder> Folders() => new()
    {
        new() { Path = "Archives" },
        new() { Path = "Archives/Clients", Keywords = new[] { "client" } },
        new() { Path = "Archives/Clients/Orion", Keywords = new[] { "orion" } },
        new() { Path = "Archives/Clients/Transports Durand", Keywords = new[] { "durand" } },
        new() { Path = "Archives/Fournisseurs", Keywords = new[] { "fournisseur" } },
        new() { Path = "Archives/Fournisseurs/Atelier Garnier", Keywords = new[] { "garnier" } },
        new() { Path = "Archives/Factures", Keywords = new[] { "facture", "avoir", "reglement" } },
        new() { Path = "Archives/Contrats", Keywords = new[] { "contrat", "avenant" } },
        new() { Path = "Archives/Interne", Keywords = new[] { "planning", "equipe", "reunion" } },
    };

    public static List<Mail> Mails() => new()
    {
        new()
        {
            Id = "m8", From = "Claire Fontaine", FromEmail = "c.fontaine@orion-industrie.fr", Organization = "Orion Industrie",
            Account = "Démonstration", AccountBrush = Demo, Time = "10:42", Category = "Client",
            Subject = "Demande de contrat de maintenance 2027",
            Body = "Bonjour,\n\nNous souhaitons renouveler notre contrat de maintenance pour 2027, avec deux visites par an et une intervention sous 48 h.\nPouvez-vous nous adresser une proposition avant le 15 janvier ?\n\nBien cordialement,\nClaire Fontaine\nResponsable achats — Orion Industrie",
            AiKind = "Contrat", AiSummary = "Demande de renouvellement de contrat : 2 visites par an, intervention sous 48 h, réponse attendue avant le 15 janvier.",
            AiDraft = "Bonjour Madame Fontaine,\n\nMerci pour votre confiance. Vous trouverez ci-joint notre proposition de contrat de maintenance 2027 : deux visites préventives par an et une intervention garantie sous 48 heures ouvrées.\n\nJe reste à votre disposition pour en parler.\n\nBien cordialement,",
        },
        new()
        {
            Id = "m9", From = "Paul Garnier", FromEmail = "paul@atelier-garnier.fr", Organization = "Atelier Garnier",
            Account = "Démonstration", AccountBrush = Demo, Time = "09:58", Category = "Fournisseur", Attachment = "PR-QUA-04_maitrise-documentaire.pdf",
            Subject = "Votre avis sur notre procédure qualité",
            Body = "Bonjour,\n\nPouvez-vous relire la procédure ci-jointe et nous donner votre avis avant notre audit ?\n\nMerci d'avance,\nPaul",
            AiKind = "Avis sur document", AiSummary = "Relecture d'une procédure de maîtrise documentaire avant audit.",
            AiDraft = "Bonjour Paul,\n\nJ'ai relu la procédure PR-QUA-04. Elle est claire ; trois points à renforcer avant l'audit :\n1. Préciser qui valide chaque document.\n2. Ajouter la durée de conservation des enregistrements.\n3. Décrire le retrait des versions périmées.\n\nBonne préparation,",
        },
        new()
        {
            Id = "m2", From = "Marc Petit", FromEmail = "m.petit@transports-durand.fr", Organization = "Transports Durand",
            Account = "Démonstration", AccountBrush = Demo, Time = "08:17", Category = "Client",
            Subject = "Demande de devis — audit interne ISO 9001",
            Body = "Bonjour,\n\nNous aurions besoin d'un devis pour un audit interne ISO 9001 sur deux jours en février.\n\nCordialement,\nMarc Petit",
            AiKind = "Devis", AiSummary = "Devis pour un audit interne ISO 9001, 2 jours en février.",
            AiDraft = "Bonjour Monsieur Petit,\n\nMerci pour votre demande. Je vous propose deux jours d'audit interne ISO 9001 en février ; vous trouverez le devis ci-joint.\nQuelles dates vous conviendraient ?\n\nCordialement,",
        },
        new()
        {
            Id = "m10", From = "Équipe OneDrive", FromEmail = "securite@0nedrive-support.co", Organization = "0nedrive-support.co",
            Account = "Démonstration", AccountBrush = Demo, Time = "08:02",
            Subject = "Action requise : votre compte sera suspendu",
            Body = "Votre espace de stockage sera supprimé dans 24 h. Cliquez ici pour confirmer votre mot de passe.",
            IsPhishing = true,
            SecurityReasons = new[]
            {
                "Le domaine « 0nedrive-support.co » imite OneDrive (un zéro à la place du « O »)",
                "Il demande votre mot de passe : Microsoft ne le fait jamais par mail",
                "Ton d'urgence (« dans 24 h ») typique d'un hameçonnage",
            },
        },
        new()
        {
            Id = "m4", From = "Julien Moreau", FromEmail = "julien@interne.local", Organization = "équipe interne",
            Account = "Démonstration", AccountBrush = Demo, Time = "Hier", Unread = false,
            Subject = "Planning de la réunion d'équipe",
            Body = "Salut,\n\nJe propose la réunion d'équipe jeudi à 14 h sur Teams. Ça te va ?\n\nJulien",
        },
        new()
        {
            Id = "m5", From = "Comptabilité Orion", FromEmail = "compta@orion-industrie.fr", Organization = "Orion Industrie",
            Account = "Démonstration", AccountBrush = Demo, Time = "Lun.", Unread = false, Category = "Facturation",
            Subject = "Règlement de la facture F-2026-118",
            Body = "Bonjour,\n\nLe règlement de la facture F-2026-118 a été effectué ce jour.\n\nService comptabilité",
        },
        new()
        {
            Id = "m11", From = "Crypto Rendement", FromEmail = "invest@crypto-rendement.top", Organization = "crypto-rendement.top",
            Account = "Démonstration", AccountBrush = Demo, Time = "Mar.", Unread = false, Folder = "Courrier indésirable",
            Subject = "Doublez votre épargne en 30 jours",
            Body = "Offre exclusive : investissez aujourd'hui et doublez votre capital.",
            IsSpam = true,
            SecurityReasons = new[] { "Promesse de gain irréaliste", "Domaine récent et inconnu (.top)", "Envoyé en masse à des milliers d'adresses" },
        },
    };

    public static List<Mail> Incoming() => new()
    {
        new()
        {
            Id = "n1", From = "Sophie Laurent", FromEmail = "s.laurent@orion-industrie.fr", Organization = "Orion Industrie",
            Account = "Démonstration", AccountBrush = Demo, Time = "maintenant", Category = "Client",
            Subject = "Avenant au contrat Orion",
            Body = "Bonjour,\n\nPouvez-vous nous envoyer l'avenant signé avant vendredi ?\n\nSophie",
        },
        new()
        {
            Id = "n2", From = "Atelier Garnier", FromEmail = "facturation@atelier-garnier.fr", Organization = "Atelier Garnier",
            Account = "Démonstration", AccountBrush = Demo, Time = "maintenant", Category = "Facturation",
            Subject = "Facture FA-2209",
            Body = "Bonjour,\n\nVeuillez trouver ci-jointe la facture FA-2209.\n\nCordialement",
        },
    };

    public static List<Contact> Contacts() => new()
    {
        new() { Name = "Claire Fontaine", Email = "c.fontaine@orion-industrie.fr", Phone = "04 72 00 11 22", Company = "Orion Industrie", Role = "Responsable achats", Favorite = true },
        new() { Name = "Paul Garnier", Email = "paul@atelier-garnier.fr", Phone = "04 92 00 33 44", Company = "Atelier Garnier", Role = "Gérant" },
        new() { Name = "Marc Petit", Email = "m.petit@transports-durand.fr", Phone = "04 91 00 55 66", Company = "Transports Durand", Role = "Responsable qualité" },
        new() { Name = "Julien Moreau", Email = "julien@interne.local", Company = "Équipe", Role = "Collègue" },
    };

    public static List<TaskItem> Tasks() => new()
    {
        new() { Title = "Envoyer la proposition de contrat à Orion", Due = "15/01/2027", Priority = "Haute", FromMail = "Demande de contrat de maintenance 2027" },
        new() { Title = "Relire la procédure PR-QUA-04", Due = "Vendredi", FromMail = "Votre avis sur notre procédure qualité" },
        new() { Title = "Préparer le devis Transports Durand", Due = "Lundi" },
        new() { Title = "Réserver la salle pour la réunion d'équipe", Due = "Jeudi", Done = true },
    };

    public static List<CalendarDay> Week()
    {
        var days = new List<CalendarDay>
        {
            new() { Label = "Lundi" }, new() { Label = "Mardi" }, new() { Label = "Mercredi" },
            new() { Label = "Jeudi", IsToday = true }, new() { Label = "Vendredi" },
        };
        days[0].Events.Add(new CalendarEvent { Time = "09:00", Title = "Audit interne — jour 1", Place = "Client" });
        days[1].Events.Add(new CalendarEvent { Time = "10:30", Title = "Point qualité Orion", Teams = true });
        days[2].Events.Add(new CalendarEvent { Time = "14:00", Title = "Rédaction du rapport", Place = "Bureau" });
        days[3].Events.Add(new CalendarEvent { Time = "14:00", Title = "Réunion d'équipe", Teams = true });
        days[3].Events.Add(new CalendarEvent { Time = "16:30", Title = "Appel Transports Durand", Place = "Téléphone" });
        days[4].Events.Add(new CalendarEvent { Time = "11:00", Title = "Revue des devis", Place = "Bureau" });
        return days;
    }
}
