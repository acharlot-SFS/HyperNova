using Nova.Core.Data;

namespace Nova.Core.Tests;

public class GraphicsChoiceTests
{
    [Fact]
    public void A_new_install_leaves_the_choice_of_card_to_automatic() => Assert.Equal("", new Settings().GraphicsDevice);

    // Once the add-on is downloaded it is used, unless switched off.
    [Fact]
    public void The_nvidia_speed_up_is_on_unless_switched_off() => Assert.True(new Settings().UseCuda);

    [Fact]
    public void The_choice_survives_being_saved_and_loaded()
    {
        var folder = Path.Combine(Path.GetTempPath(), "nova-gpu-" + Guid.NewGuid().ToString("N"));
        try
        {
            var first = new DataStore(folder, new NoProtection());
            first.Settings.GraphicsDevice = "Some Card";
            first.Settings.UseCuda = false;
            first.SaveSettings();

            var second = new DataStore(folder, new NoProtection()).Settings;
            Assert.Equal("Some Card", second.GraphicsDevice);
            Assert.False(second.UseCuda);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
