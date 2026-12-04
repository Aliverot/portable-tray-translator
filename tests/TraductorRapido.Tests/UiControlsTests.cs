using System.Runtime.InteropServices;
using TraductorRapido.Interop;
using TraductorRapido.Models;
using TraductorRapido.Services;
using TraductorRapido.UI;
using Xunit;

namespace TraductorRapido.Tests;

public sealed class UiControlsTests
{
    private const int EM_REPLACESEL = 0x00C2;

    [Fact]
    public void DarkScrollTextBox_PreservesHandleAndCanUndoWhenExceedingThreeLines()
    {
        RunOnStaThread(() =>
        {
            using var form = new Form { Size = new Size(300, 200) };
            using var textBox = new DarkScrollTextBox
            {
                Bounds = new Rectangle(10, 10, 220, 48),
                Font = new Font("Segoe UI", 12f, GraphicsUnit.Pixel)
            };
            form.Controls.Add(textBox);
            nint initialHandle = textBox.Handle;

            // Simular edición de usuario con fCanUndo=1 (EM_REPLACESEL) que supera 3 líneas visibles.
            nint textPtr = Marshal.StringToHGlobalUni("Línea 1\r\nLínea 2\r\nLínea 3\r\nLínea 4\r\nLínea 5\r\nLínea 6");
            try
            {
                _ = NativeMethods.SendMessage(textBox.Handle, EM_REPLACESEL, 1, textPtr);
            }
            finally
            {
                Marshal.FreeHGlobal(textPtr);
            }
            textBox.RefreshScrollBars();

            Assert.Equal(initialHandle, textBox.Handle);
            Assert.Equal(ScrollBars.Vertical, textBox.ScrollBars);
            Assert.True(textBox.CanUndo);
        });
    }

    [Fact]
    public void DarkComboBox_ConfiguresDropDownListAndDpiScaling()
    {
        RunOnStaThread(() =>
        {
            using var combo = new DarkComboBox();
            combo.Items.Add("Auto");
            combo.Items.Add("Google");
            combo.SelectedIndex = 0;
            combo.ApplyDpiScale();

            Assert.Equal(ComboBoxStyle.DropDownList, combo.DropDownStyle);
            Assert.Equal(12, combo.MaxDropDownItems);
            Assert.True(combo.ItemHeight >= 16);
            Assert.Equal(2, combo.Items.Count);
        });
    }

    [Fact]
    public void FloatingTranslatorForm_FiltersLanguagesForDeepL_HidesApiKeys_AndUsesNoneAutoScale()
    {
        RunOnStaThread(() =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "TraductorUiTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var configService = new ConfigService(tempDir);
                using var httpClient = new HttpClient();
                var translationService = new TranslationService(httpClient);
                using var form = new FloatingTranslatorForm(configService, translationService);

                Assert.Equal(AutoScaleMode.None, form.AutoScaleMode);
                Assert.True(form.QuickKeyInput.UseSystemPasswordChar);
                Assert.True(form.ManagerDeepLKeyInput.UseSystemPasswordChar);
                Assert.True(form.ManagerAzureKeyInput.UseSystemPasswordChar);

                int autoCount = form.TargetLanguageSelector.Items.Count;
                Assert.True(autoCount > 90);

                // Cambiar a DeepL (API) debe filtrar dinámicamente la lista de idiomas.
                int deepLIndex = ProviderModeHelper.IndexOf(ProviderMode.DeepL);
                form.ProviderSelector.SelectedIndex = deepLIndex;

                int deepLCount = form.TargetLanguageSelector.Items.Count;
                Assert.True(deepLCount < autoCount);
                Assert.True(deepLCount >= 25);
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        });
    }

    [Theory]
    [InlineData("ConsoleWindowClass", true)]
    [InlineData("CASCADIA_HOSTING_WINDOW_CLASS", true)]
    [InlineData("VirtualConsoleClass", true)]
    [InlineData("mintty", true)]
    [InlineData("PuTTY", true)]
    [InlineData("org.wezfurlong.wezterm", true)]
    [InlineData("Window Class", true)]
    [InlineData("Notepad", false)]
    [InlineData("Chrome_WidgetWin_1", false)]
    public void SelectionCaptureService_ConsoleClassDetection_WorksAsExpected(string className, bool expectedConsole)
    {
        Assert.Equal(expectedConsole, SelectionCaptureService.IsConsoleWindowClassName(className));
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured is not null)
        {
            throw new AggregateException("Error ejecutando prueba UI en hilo STA.", captured);
        }
    }
}
