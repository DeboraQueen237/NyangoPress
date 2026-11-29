using MudBlazor;

namespace NyangoPress.Web.Components.Pages;

public static class PublicContent
{
    public record Service(string Icon, string TitleFr, string TextFr, string TitleEn, string TextEn);
    public record Step(string LabelFr, string TextFr, string LabelEn, string TextEn, string Color);
    public record Review(string TextFr, string AuthorFr, string TextEn, string AuthorEn);

    public static readonly Service[] Services =
    {
        new(Icons.Material.Filled.LocalLaundryService,
            "Lavage de vêtements", "Vos habits du quotidien, lavés avec soin.",
            "Garment Washing", "Your everyday garments, washed with care."),
        new(Icons.Material.Filled.Checkroom,
            "Repassage", "Un repassage net, prêt à porter sur cintre.",
            "Ironing & Pressing", "Crisp pressing, ready to wear on hangers."),
        new(Icons.Material.Filled.DryCleaning,
            "Nettoyage à sec", "Costumes, robes et tissus délicats.",
            "Dry Cleaning", "Suits, dresses and delicate fabrics."),
        new(Icons.Material.Filled.CleaningServices,
            "Nettoyage de chaussures", "Vos chaussures remises à neuf.",
            "Shoe Care", "Your footwear restored like new."),
        new(Icons.Material.Filled.LocalShipping,
            "Collecte et livraison à domicile", "Nous passons chez vous, vous ne bougez pas.",
            "Home Pickup & Delivery", "We come to your doorstep effortlessly.")
    };

    public static readonly Step[] Steps =
    {
        new("Commande", "Vous passez votre commande.", "Order", "You place your order.", "#64748B"),
        new("Collecte", "Nous récupérons vos vêtements.", "Pickup", "We collect your garments.", "#0E7490"),
        new("Nettoyage", "Nous les nettoyons.", "Cleaning", "We clean and inspect them.", "#19B5C6"),
        new("Livraison", "Nous vous les livrons.", "Delivery", "We deliver straight to your door.", "#16A34A")
    };

    public static readonly Review[] Reviews =
    {
        new("Mes chemises sont revenues impeccables, et j'ai suivi chaque étape depuis mon téléphone.", "Cliente, Douala",
            "My shirts came back spotless, and I tracked every step from my phone.", "Customer, Douala"),
        new("La livraison à domicile m'a fait gagner un temps précieux.", "Client, Akwa",
            "Home delivery saved me so much valuable time.", "Customer, Akwa"),
        new("Les photos à la réception m'ont rassuré sur l'état de mon costume.", "Client, Bonapriso",
            "Intake photos gave me total peace of mind for my suit.", "Customer, Bonapriso")
    };
}
