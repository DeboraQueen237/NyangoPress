using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Orders;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Orders;
using NyangoPress.Domain.Settings;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Persistence;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NyangoPress.Infrastructure.Documents;

/// <summary>
/// Générateur PDF professionnel (QuestPDF) : Factures A4, Reçus de paiement, Tickets thermiques 80 mm,
/// Étiquettes vêtements QR individuelles et Bons de commande fournisseurs.
/// Chaque document comporte un code unique, un libellé unique et un QR code unique vérifiable.
/// </summary>
public sealed class DocumentService(AppDbContext db, IQrCodeService qrService)
{
    private const string RoyalIndigo = "#14213D";
    private const string SatinTeal = "#0D9488";
    private const string ChampagneGold = "#D99B26";
    private const string SoftSurface = "#F5F6FA";
    private const string SlateText = "#475569";

    static DocumentService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public async Task<(byte[] Pdf, string FileName)?> GenerateInvoicePdfAsync(Guid orderId, CancellationToken ct = default)
    {
        var order = await LoadOrderAsync(orderId, ct);
        if (order is null) return null;

        var company = await LoadCompanyInfoAsync(ct);
        var logoBytes = LoadBrandLogoBytes();
        var invoiceCode = string.IsNullOrWhiteSpace(order.InvoiceNumber) ? $"FAC-{order.TicketNumber}" : order.InvoiceNumber;
        var receiptCode = string.IsNullOrWhiteSpace(order.ReceiptNumber) ? $"REC-{order.TicketNumber}" : order.ReceiptNumber;
        var docLabel = string.IsNullOrWhiteSpace(order.DocumentLabel)
            ? $"FACTURE #{invoiceCode} · TICKET #{order.TicketNumber} · {order.Customer?.FullName}"
            : order.DocumentLabel;
        var qrPayload = string.IsNullOrWhiteSpace(order.DocumentQrCode)
            ? $"NYP-FAC|{invoiceCode}|{order.TicketNumber}|{order.Id:N}"[..48]
            : order.DocumentQrCode;
        var qrPng = qrService.GeneratePng(qrPayload, 6);

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(t => t.FontSize(9.5f).FontColor("#0F172A"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            if (logoBytes is not null)
                            {
                                left.Item().Height(42).Image(logoBytes).FitHeight();
                            }
                            else
                            {
                                left.Item().Text("NyangoPress").FontSize(22).Bold().FontColor(RoyalIndigo);
                            }
                            left.Item().PaddingTop(4).Text(company.Name).Bold().FontSize(11).FontColor(RoyalIndigo);
                            left.Item().Text($"{company.Address} · {company.Phone}").FontSize(8.5f).FontColor(SlateText);
                            if (!string.IsNullOrWhiteSpace(company.Email))
                                left.Item().Text(company.Email).FontSize(8.5f).FontColor(SlateText);
                        });

                        row.ConstantItem(105).AlignRight().Column(qrCol =>
                        {
                            qrCol.Item().Border(1).BorderColor("#CBD5E1").Padding(4).Background("#FFFFFF")
                                .Width(82).Height(82).Image(qrPng);
                            qrCol.Item().PaddingTop(2).AlignCenter().Text(invoiceCode).FontSize(7.5f).Bold().FontColor(RoyalIndigo);
                        });
                    });

                    col.Item().PaddingVertical(8).LineHorizontal(2).LineColor(ChampagneGold);

                    col.Item().Background(RoyalIndigo).Padding(10).Row(banner =>
                    {
                        banner.RelativeItem().Column(bLeft =>
                        {
                            bLeft.Item().Text(order.BalanceFcfa <= 0m ? "FACTURE & REÇU ACQUITTÉ" : "FACTURE / BON DE DÉPÔT PRESSING")
                                .FontSize(12).Bold().FontColor("#FFFFFF");
                            bLeft.Item().Text(docLabel).FontSize(8.5f).FontColor("#5EEAD4");
                        });
                        banner.ConstantItem(175).AlignRight().Column(bRight =>
                        {
                            bRight.Item().Text($"Facture : {invoiceCode}").FontSize(9).Bold().FontColor("#F5C156");
                            bRight.Item().Text($"Reçu : {receiptCode}").FontSize(8.5f).FontColor("#E2E8F0");
                            bRight.Item().Text($"Émis le : {order.CreatedAt.ToLocalTime():dd/MM/yyyy HH:mm}").FontSize(8).FontColor("#CBD5E1");
                        });
                    });
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);

                    // Bloc Client & Livraison
                    col.Item().Row(infoRow =>
                    {
                        infoRow.Spacing(10);
                        infoRow.RelativeItem().Background(SoftSurface).Border(1).BorderColor("#E2E8F0").Padding(10).Column(c =>
                        {
                            c.Item().Text("CLIENT").FontSize(8).Bold().FontColor(SatinTeal);
                            c.Item().Text(order.Customer?.FullName ?? "-").Bold().FontSize(11);
                            c.Item().Text($"Tél : {order.Customer?.Phone ?? "-"}").FontSize(9);
                            if (!string.IsNullOrWhiteSpace(order.Customer?.Email))
                                c.Item().Text($"E-mail : {order.Customer.Email}").FontSize(8.5f).FontColor(SlateText);
                            if (!string.IsNullOrWhiteSpace(order.Customer?.CustomerCode))
                                c.Item().Text($"Code client : {order.Customer.CustomerCode}").FontSize(8).FontColor(SlateText);
                        });

                        infoRow.RelativeItem().Background(SoftSurface).Border(1).BorderColor("#E2E8F0").Padding(10).Column(c =>
                        {
                            c.Item().Text("DÉTAILS COMMANDE").FontSize(8).Bold().FontColor(SatinTeal);
                            c.Item().Text($"Ticket unique : {order.TicketNumber}").Bold().FontSize(10);
                            c.Item().Text($"Code retrait : {order.TrackingCode}").FontSize(9);
                            c.Item().Text($"Retrait prévu : {order.PromisedAt.ToLocalTime():dd/MM/yyyy HH:mm}").FontSize(9);
                            c.Item().Text($"Mode : {order.DeliveryOption} {(order.IsExpress ? "· EXPRESS" : "")}").FontSize(8.5f).FontColor(RoyalIndigo).Bold();
                        });
                    });

                    // Tableau des vêtements
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(24);
                            cols.RelativeColumn(2.4f);
                            cols.RelativeColumn(1.8f);
                            cols.RelativeColumn(1.4f);
                            cols.ConstantColumn(68);
                            cols.ConstantColumn(74);
                        });

                        table.Header(h =>
                        {
                            static IContainer HeadCell(IContainer c) => c.Background(RoyalIndigo).Padding(6);
                            h.Cell().Element(HeadCell).Text("#").Bold().FontColor("#FFFFFF").FontSize(8.5f);
                            h.Cell().Element(HeadCell).Text("Article & Code QR").Bold().FontColor("#FFFFFF").FontSize(8.5f);
                            h.Cell().Element(HeadCell).Text("Prestation").Bold().FontColor("#FFFFFF").FontSize(8.5f);
                            h.Cell().Element(HeadCell).Text("Détails / Portant").Bold().FontColor("#FFFFFF").FontSize(8.5f);
                            h.Cell().Element(HeadCell).AlignRight().Text("Majoration").Bold().FontColor("#FFFFFF").FontSize(8.5f);
                            h.Cell().Element(HeadCell).AlignRight().Text("Net FCFA").Bold().FontColor("#FFFFFF").FontSize(8.5f);
                        });

                        var idx = 1;
                        foreach (var item in order.Items.OrderBy(i => i.QrCode))
                        {
                            var bg = idx % 2 == 0 ? "#F8FAFC" : "#FFFFFF";
                            IContainer DataCell(IContainer c) => c.Background(bg).BorderBottom(1).BorderColor("#E2E8F0").Padding(6);

                            table.Cell().Element(DataCell).Text(idx.ToString()).FontSize(8.5f);
                            table.Cell().Element(DataCell).Column(c =>
                            {
                                c.Item().Text(item.GarmentName).Bold().FontSize(9);
                                c.Item().Text($"QR: {item.QrCode}").FontSize(7.5f).FontColor(SlateText);
                            });
                            table.Cell().Element(DataCell).Column(c =>
                            {
                                c.Item().Text(item.ServiceName).FontSize(8.5f);
                                if (item.IsExpress || item.IsBulky)
                                    c.Item().Text($"{(item.IsExpress ? "Express " : "")}{(item.IsBulky ? "Volumineux" : "")}").FontSize(7.5f).FontColor(ChampagneGold).Bold();
                            });
                            table.Cell().Element(DataCell).Text(
                                string.Join(" · ", new[] { item.Color, item.Brand, item.StorageLocation?.Code is { } sc ? $"Cintre {sc}" : null }
                                    .Where(s => !string.IsNullOrWhiteSpace(s)))).FontSize(8);
                            table.Cell().Element(DataCell).AlignRight().Text(item.SurchargeFcfa > 0 ? $"+{item.SurchargeFcfa:N0}" : "-").FontSize(8.5f);
                            table.Cell().Element(DataCell).AlignRight().Text($"{item.FinalPriceFcfa:N0}").Bold().FontSize(9);
                            idx++;
                        }
                    });

                    // Totaux
                    col.Item().AlignRight().Width(250).Background(SoftSurface).Border(1).BorderColor("#CBD5E1").Padding(10).Column(tot =>
                    {
                        tot.Spacing(3);
                        void RowLine(string label, string val, bool bold = false, string? color = null)
                        {
                            tot.Item().Row(r =>
                            {
                                var left = r.RelativeItem().Text(label).FontSize(bold ? 10.5f : 9);
                                var right = r.ConstantItem(95).AlignRight().Text(val).FontSize(bold ? 10.5f : 9);
                                if (bold) { left.Bold(); right.Bold(); }
                                if (color is not null) { left.FontColor(color); right.FontColor(color); }
                            });
                        }

                        RowLine("Sous-total articles", $"{order.SubtotalFcfa:N0} FCFA");
                        if (order.DeliveryFeeFcfa > 0) RowLine("Frais livraison / collecte", $"{order.DeliveryFeeFcfa:N0} FCFA");
                        if (order.StorageFeeFcfa > 0) RowLine("Frais de garde", $"{order.StorageFeeFcfa:N0} FCFA");
                        if (order.DiscountFcfa > 0) RowLine($"Remise ({order.PromoCode ?? "Promo"})", $"-{order.DiscountFcfa:N0} FCFA", false, "#15803D");
                        tot.Item().PaddingVertical(3).LineHorizontal(1).LineColor("#CBD5E1");
                        RowLine("TOTAL À PAYER", $"{(order.TotalFcfa + order.StorageFeeFcfa):N0} FCFA", true, RoyalIndigo);
                        RowLine("Montant réglé", $"{order.PaidFcfa:N0} FCFA", false, SatinTeal);
                        RowLine("Reste à régler", $"{order.BalanceFcfa:N0} FCFA", true, order.BalanceFcfa > 0 ? "#DC2626" : "#15803D");
                    });

                    // Conditions & Identifiant QR unique
                    col.Item().PaddingTop(6).BorderTop(1).BorderColor("#E2E8F0").PaddingTop(6).Column(foot =>
                    {
                        foot.Item().Text($"Code QR unique de vérification : {qrPayload}").FontSize(7.8f).FontColor(SlateText);
                        foot.Item().Text(order.TermsSummary ?? "Conditions générales de pressing acceptées au dépôt. Garde gratuite 7 jours.").FontSize(7.8f).FontColor(SlateText);
                    });
                });

                page.Footer().AlignCenter().Text($"NyangoPress — {company.Name} · Document officiel authentifié par QR code unique · {invoiceCode}")
                    .FontSize(7.5f).FontColor(SlateText);
            });
        }).GeneratePdf();

        return (pdf, $"{invoiceCode}.pdf");
    }

    public async Task<(byte[] Pdf, string FileName)?> GenerateThermalTicketPdfAsync(Guid orderId, CancellationToken ct = default)
    {
        var order = await LoadOrderAsync(orderId, ct);
        if (order is null) return null;

        var company = await LoadCompanyInfoAsync(ct);
        var qrPayload = string.IsNullOrWhiteSpace(order.DocumentQrCode) ? $"NYP-TKT|{order.TicketNumber}" : order.DocumentQrCode;
        var qrPng = qrService.GeneratePng(qrPayload, 5);

        // Format ticket thermique 80 mm (226 pt de large)
        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.ContinuousSize(80, Unit.Millimetre);
                page.Margin(5, Unit.Millimetre);
                page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor("#0F172A"));

                page.Content().Column(col =>
                {
                    col.Spacing(4);
                    col.Item().AlignCenter().Text("NYANGOPRESS").FontSize(13).Bold().FontColor(RoyalIndigo);
                    col.Item().AlignCenter().Text(company.Name).FontSize(8).Bold();
                    col.Item().AlignCenter().Text(company.Phone).FontSize(7.5f).FontColor(SlateText);
                    col.Item().LineHorizontal(1).LineColor(RoyalIndigo);

                    col.Item().AlignCenter().Text($"TICKET {order.TicketNumber}").FontSize(11).Bold().FontColor(RoyalIndigo);
                    col.Item().AlignCenter().Text($"Facture: {order.InvoiceNumber} · Reçu: {order.ReceiptNumber}").FontSize(7).FontColor(SlateText);
                    col.Item().Text($"Client : {order.Customer?.FullName ?? "-"}").Bold();
                    col.Item().Text($"Date : {order.CreatedAt.ToLocalTime():dd/MM/yyyy HH:mm}").FontSize(7.5f);
                    col.Item().Text($"Retrait : {order.PromisedAt.ToLocalTime():dd/MM/yyyy HH:mm}").FontSize(7.5f).Bold();
                    col.Item().LineHorizontal(0.8f).LineColor("#94A3B8");

                    foreach (var item in order.Items.OrderBy(i => i.QrCode))
                    {
                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().Text(item.GarmentName).Bold().FontSize(8);
                                c.Item().Text($"{item.ServiceName} · {item.QrCode}").FontSize(6.8f).FontColor(SlateText);
                            });
                            r.ConstantItem(52).AlignRight().Text($"{item.FinalPriceFcfa:N0} F").Bold().FontSize(8);
                        });
                    }

                    col.Item().LineHorizontal(0.8f).LineColor("#94A3B8");
                    col.Item().Row(r => { r.RelativeItem().Text("TOTAL").Bold().FontSize(9.5f); r.ConstantItem(64).AlignRight().Text($"{order.TotalFcfa:N0} FCFA").Bold().FontSize(9.5f); });
                    col.Item().Row(r => { r.RelativeItem().Text("Payé"); r.ConstantItem(64).AlignRight().Text($"{order.PaidFcfa:N0} FCFA"); });
                    col.Item().Row(r => { r.RelativeItem().Text("Reste").Bold(); r.ConstantItem(64).AlignRight().Text($"{order.BalanceFcfa:N0} FCFA").Bold(); });

                    col.Item().PaddingTop(6).AlignCenter().Width(105).Height(105).Image(qrPng);
                    col.Item().AlignCenter().Text(qrPayload).FontSize(6.5f).FontColor(SlateText);
                    col.Item().AlignCenter().Text("Merci de votre confiance !").FontSize(7.5f).Italic();
                });
            });
        }).GeneratePdf();

        return (pdf, $"TICKET-{order.TicketNumber}.pdf");
    }

    public async Task<(byte[] Pdf, string FileName)?> GenerateGarmentTagsPdfAsync(Guid orderId, CancellationToken ct = default)
    {
        var order = await LoadOrderAsync(orderId, ct);
        if (order is null) return null;

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(22);
                page.DefaultTextStyle(t => t.FontSize(9).FontColor("#0F172A"));

                page.Header().PaddingBottom(10).Row(r =>
                {
                    r.RelativeItem().Text($"ÉTIQUETTES VÊTEMENTS QR — {order.TicketNumber} ({order.Customer?.FullName})").FontSize(12).Bold().FontColor(RoyalIndigo);
                    r.ConstantItem(120).AlignRight().Text($"{order.Items.Count} pièce(s)").Bold().FontColor(SatinTeal);
                });

                page.Content().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.RelativeColumn();
                        cols.RelativeColumn();
                    });

                    var n = 1;
                    foreach (var item in order.Items.OrderBy(i => i.QrCode))
                    {
                        var tagQr = qrService.GeneratePng(item.QrCode, 5);
                        table.Cell().Padding(6).Border(1.5f).BorderColor(RoyalIndigo).Background("#FFFFFF").Padding(10).Row(row =>
                        {
                            row.ConstantItem(74).Height(74).Image(tagQr);
                            row.RelativeItem().PaddingLeft(8).Column(c =>
                            {
                                c.Item().Text($"PIÈCE {n}/{order.Items.Count} · {order.TicketNumber}").FontSize(8).Bold().FontColor(ChampagneGold);
                                c.Item().Text(item.GarmentName).FontSize(11).Bold().FontColor(RoyalIndigo);
                                c.Item().Text(item.ServiceName).FontSize(8.5f).FontColor(SatinTeal).Bold();
                                c.Item().Text($"Client : {order.Customer?.FullName ?? "-"}").FontSize(8);
                                c.Item().Text($"QR : {item.QrCode}").FontSize(7.5f).FontColor(SlateText);
                                if (!string.IsNullOrWhiteSpace(item.Color) || !string.IsNullOrWhiteSpace(item.Brand))
                                    c.Item().Text($"{item.Color} {item.Brand}".Trim()).FontSize(7.5f);
                                if (item.StorageLocation is not null)
                                    c.Item().Text($"Emplacement : {item.StorageLocation.Code}").FontSize(8).Bold().FontColor("#15803D");
                            });
                        });
                        n++;
                    }
                });
            });
        }).GeneratePdf();

        return (pdf, $"ETIQUETTES-{order.TicketNumber}.pdf");
    }

    public async Task<(byte[] Pdf, string FileName)?> GeneratePurchaseOrderPdfAsync(Guid poId, CancellationToken ct = default)
    {
        var po = await db.Set<PurchaseOrder>()
            .AsNoTracking()
            .Include(x => x.Supplier)
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.Id == poId, ct);
        if (po is null) return null;

        var company = await LoadCompanyInfoAsync(ct);
        var qrPayload = $"NYP-PO|{po.Number}|{po.Id:N}"[..40];
        var qrPng = qrService.GeneratePng(qrPayload, 5);

        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(t => t.FontSize(9.5f));

                page.Header().Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text($"BON DE COMMANDE FOURNISSEUR #{po.Number}").FontSize(14).Bold().FontColor(RoyalIndigo);
                        c.Item().Text($"{company.Name} · {company.Phone}").FontSize(8.5f).FontColor(SlateText);
                        c.Item().PaddingTop(4).Text($"Fournisseur : {po.Supplier?.Name ?? "-"}").Bold();
                    });
                    r.ConstantItem(80).Height(80).Image(qrPng);
                });

                page.Content().PaddingVertical(14).Column(col =>
                {
                    col.Item().Text($"Statut : {po.Status} · Date : {po.CreatedAt.ToLocalTime():dd/MM/yyyy}").FontSize(9).FontColor(SatinTeal).Bold();
                    col.Item().PaddingTop(8).Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(3); c.ConstantColumn(80); c.ConstantColumn(90); c.ConstantColumn(95); });
                        t.Header(h =>
                        {
                            h.Cell().Background(RoyalIndigo).Padding(6).Text("Produit ID").Bold().FontColor("#FFFFFF");
                            h.Cell().Background(RoyalIndigo).Padding(6).AlignRight().Text("Qté").Bold().FontColor("#FFFFFF");
                            h.Cell().Background(RoyalIndigo).Padding(6).AlignRight().Text("P.U. FCFA").Bold().FontColor("#FFFFFF");
                            h.Cell().Background(RoyalIndigo).Padding(6).AlignRight().Text("Sous-total").Bold().FontColor("#FFFFFF");
                        });
                        foreach (var l in po.Lines)
                        {
                            t.Cell().BorderBottom(1).BorderColor("#E2E8F0").Padding(6).Text(l.ProductId.ToString()[..8]);
                            t.Cell().BorderBottom(1).BorderColor("#E2E8F0").Padding(6).AlignRight().Text($"{l.QuantityOrdered:N2}");
                            t.Cell().BorderBottom(1).BorderColor("#E2E8F0").Padding(6).AlignRight().Text($"{l.UnitPrice:N0}");
                            t.Cell().BorderBottom(1).BorderColor("#E2E8F0").Padding(6).AlignRight().Text($"{(l.QuantityOrdered * l.UnitPrice):N0}").Bold();
                        }
                    });
                    col.Item().PaddingTop(10).AlignRight().Text($"TOTAL : {po.Total:N0} FCFA").FontSize(12).Bold().FontColor(RoyalIndigo);
                    col.Item().PaddingTop(12).Text($"QR unique : {qrPayload}").FontSize(8).FontColor(SlateText);
                });
            });
        }).GeneratePdf();

        return (pdf, $"BC-{po.Number}.pdf");
    }

    private Task<Order?> LoadOrderAsync(Guid orderId, CancellationToken ct)
        => db.Set<Order>()
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Items).ThenInclude(i => i.StorageLocation)
            .Include(o => o.DeliveryOrder)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct);

    private async Task<(string Name, string Address, string Phone, string Email)> LoadCompanyInfoAsync(CancellationToken ct)
    {
        var dict = await db.Set<Setting>().AsNoTracking()
            .Where(s => s.BranchId == DefaultBranch.Id)
            .ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase, ct);

        return (
            dict.TryGetValue("company.name", out var n) && !string.IsNullOrWhiteSpace(n) ? n : "NyangoPress Pressing",
            dict.TryGetValue("company.address", out var a) && !string.IsNullOrWhiteSpace(a) ? a : "Douala, Cameroun",
            dict.TryGetValue("company.phone", out var p) && !string.IsNullOrWhiteSpace(p) ? p : "+237 699 00 11 22",
            dict.TryGetValue("company.email", out var e) ? e : "contact@nyangopress.cm");
    }

    private static byte[]? LoadBrandLogoBytes()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", "logo-full.png"),
            Path.Combine(AppContext.BaseDirectory, "assets", "branding", "logo-full.png"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "assets", "branding", "logo-full.png"),
            Path.Combine(Directory.GetCurrentDirectory(), "assets", "branding", "logo-full.png"),
            Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "assets", "branding", "logo-full.png")
        };
        foreach (var path in candidates)
        {
            try
            {
                var full = Path.GetFullPath(path);
                if (File.Exists(full)) return File.ReadAllBytes(full);
            }
            catch (IOException)
            {
                // Essayer le chemin de repli suivant
            }
        }
        return null;
    }
}
