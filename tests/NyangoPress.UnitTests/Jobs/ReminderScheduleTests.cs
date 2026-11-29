using NyangoPress.Infrastructure.Jobs;
using Xunit;

namespace NyangoPress.UnitTests.Jobs;

public class ReminderScheduleTests
{
    private static readonly DateOnly Pret = new(2026, 12, 1);
    private static readonly int[] Rappels = [2, 1, 0];

    [Theory]
    [InlineData(6, 2)]   // garde gratuite de 7 jours : fin le 8, J-2 = le 6
    [InlineData(7, 1)]
    [InlineData(8, 0)]
    public void Les_rappels_J2_J1_J_tombent_les_bons_jours(int jour, int joursRestants)
        => Assert.Equal(joursRestants, ReminderSchedule.PickupDaysLeft(Pret, new DateOnly(2026, 12, jour), 7, Rappels));

    [Theory]
    [InlineData(1)]   // le jour même : le message « prête » suffit
    [InlineData(3)]
    [InlineData(9)]   // garde gratuite dépassée : place aux relances d'abandon
    public void Pas_de_rappel_les_autres_jours(int jour)
        => Assert.Null(ReminderSchedule.PickupDaysLeft(Pret, new DateOnly(2026, 12, jour), 7, Rappels));

    [Fact]
    public void Aucune_relance_avant_14_jours()
        => Assert.Equal(ReminderSchedule.AbandonmentKind.None,
            ReminderSchedule.AbandonmentStep(Pret, Pret.AddDays(13), [14, 30], 60).Kind);

    [Fact]
    public void Une_seule_relance_meme_si_la_tache_a_manque_des_jours()
    {
        // 45 jours : les relances 14 et 30 sont dépassées, on n'envoie que la plus récente.
        var (kind, step) = ReminderSchedule.AbandonmentStep(Pret, Pret.AddDays(45), [14, 30], 60);
        Assert.Equal(ReminderSchedule.AbandonmentKind.Reminder, kind);
        Assert.Equal(30, step);
    }

    [Fact]
    public void Dernier_avis_a_60_jours()
        => Assert.Equal(ReminderSchedule.AbandonmentKind.FinalNotice,
            ReminderSchedule.AbandonmentStep(Pret, Pret.AddDays(60), [14, 30], 60).Kind);

    [Theory]
    [InlineData("699 12 34 56", "+237699123456")]
    [InlineData("+237 699-12-34-56", "+237699123456")]
    [InlineData("00237699123456", "+237699123456")]
    [InlineData("237699123456", "+237699123456")]
    public void Les_numeros_clients_sont_mis_au_format_international(string saisi, string attendu)
        => Assert.Equal(attendu, ReminderSchedule.ToE164(saisi, "237"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    public void Un_numero_inexploitable_donne_null(string? saisi)
        => Assert.Null(ReminderSchedule.ToE164(saisi, "237"));
}
