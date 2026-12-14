using System.Text;
using System.Text.Json;
using RMS.Application.DTOs;
using RMS.Application.Printing;
using RMS.Tests.Support;

namespace RMS.Tests.Printing;

// Server printing must send the printer the same bytes as the browser does. The expected output
// comes from the frontend's own builders: see Golden/generate.js.
public class EscPosRendererTests
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private static List<JsonElement> Cases() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Printing", "Golden", "escpos.json")))
            .RootElement.EnumerateArray().ToList();

    public static IEnumerable<object[]> Names() => Cases().Select(c => new object[] { c.GetProperty("name").GetString()! });

    [Theory]
    [MemberData(nameof(Names))]
    public void Matches_what_the_browser_prints(string name)
    {
        var c = Cases().Single(x => x.GetProperty("name").GetString() == name);
        var format = c.GetProperty("format").GetString()!;
        var width = EscPosRenderer.LineWidthFor(format);
        var clock = TestClock.Colombo();
        T Input<T>() => c.GetProperty("input").Deserialize<T>(Json)!;
        string Restaurant() => c.GetProperty("restaurantName").GetString()!;

        var actual = c.GetProperty("kind").GetString() switch
        {
            "kot" => EscPosRenderer.KitchenTicket(Input<KitchenTicketDto>(), width, Restaurant(),
                c.GetProperty("isReprint").GetBoolean(), clock.ToLocal),
            "cancel" => EscPosRenderer.CancelledSlip(Input<KitchenTicketDto>(), width, Restaurant(), clock.ToLocal),
            "void" => EscPosRenderer.VoidSlip(Input<KitchenTicketDto>(), Input<KitchenTicketDto>().Items[0], width, Restaurant(), clock.ToLocal),
            "receipt" => EscPosRenderer.Receipt(Input<ReceiptDto>(), width, clock.ToLocal),
            _ => EscPosRenderer.TestPage("Kitchen", "XP-80", format)
        };

        var expected = Convert.FromBase64String(c.GetProperty("expected").GetString()!);
        // Compared as text so that a difference is readable; the bytes are all ASCII.
        Assert.Equal(Encoding.Latin1.GetString(expected), Encoding.Latin1.GetString(actual));
    }
}
