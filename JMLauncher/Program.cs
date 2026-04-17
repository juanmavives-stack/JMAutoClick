using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace JMLauncher
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
        }
    }

    public class LauncherForm : Form
    {
        private Label lblStatus;
        private Label lblPerc;
        private Panel pbWrap, pbFill;
        private string versionPath = Path.Combine(Application.StartupPath, "version.txt");
        private string exeName = Path.Combine(Application.StartupPath, "JMAutoClick.exe");
        private string apiURL = "https://script.google.com/macros/s/AKfycbyjLN22dgPczxA2UlxAou229-gEzwI5hkw7kMO3rwxvIaHU6ASdUEDZMcagzQvtWJVy/exec?action=update";

        public LauncherForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            Size = new Size(350, 150);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(30, 30, 30);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9);

            Label lblTitle = new Label {
                Text = "JM Auto Clicker - Updater",
                ForeColor = Color.FromArgb(0, 200, 255),
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Location = new Point(10, 10),
                AutoSize = true
            };
            Controls.Add(lblTitle);

            lblStatus = new Label { Text = "Verificando versión...", Location = new Point(18, 55), AutoSize = true, ForeColor = Color.LightGray };
            Controls.Add(lblStatus);
            lblPerc = new Label { Text = "", Location = new Point(300, 55), AutoSize = true, ForeColor = Color.White };
            Controls.Add(lblPerc);

            pbWrap = new Panel { Location = new Point(20, 80), Size = new Size(310, 15), BackColor = Color.FromArgb(60, 60, 60) };
            pbFill = new Panel { Location = new Point(0, 0), Size = new Size(0, 15), BackColor = Color.FromArgb(0, 180, 100) };
            pbWrap.Controls.Add(pbFill);
            Controls.Add(pbWrap);

            Shown += async (s, e) => { await RunUpdateFlow(); };
        }

        private async Task RunUpdateFlow()
        {
            try {
                using (HttpClient client = new HttpClient()) {
                    client.Timeout = TimeSpan.FromSeconds(15);
                    var res = await client.GetAsync(apiURL);
                    string data = await res.Content.ReadAsStringAsync();

                    if (data.Contains("|")) {
                        string[] parts = data.Split('|');
                        string serverVersion = parts[0].Trim();
                        string downloadUrl = parts[1].Trim();

                        string localVersion = File.Exists(versionPath) ? File.ReadAllText(versionPath).Trim() : "0.0";

                        if (serverVersion != localVersion) {
                            Invoke((MethodInvoker)delegate {
                                lblStatus.Text = "Nueva versión disponible: " + serverVersion;
                                pbFill.Width = pbWrap.Width;
                            });

                            DialogResult result = MessageBox.Show(
                                $"Hay una nueva versión disponible ({serverVersion}).\n\n" +
                                $"Visitá el sitio para descargarla:\nhttps://jmautoclick.com\n\n" +
                                "¿Abrir el sitio de descarga?",
                                "Actualización disponible",
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Information
                            );

                            if (result == DialogResult.Yes) {
                                Process.Start(new ProcessStartInfo("https://jmautoclick.com") { UseShellExecute = true });
                            }
                        } else {
                            Invoke((MethodInvoker)delegate {
                                lblStatus.Text = "Versión actualizada ✓";
                                pbFill.Width = pbWrap.Width;
                            });
                        }
                    }
                }
            } catch {
                Invoke((MethodInvoker)delegate { lblStatus.Text = "Sin conexión — iniciando versión local..."; });
            }

            // Launch the main app
            try {
                if (File.Exists(exeName)) {
                    Process.Start(new ProcessStartInfo(exeName) { UseShellExecute = true });
                } else {
                    MessageBox.Show(
                        "No se encontró JMAutoClick.exe en esta carpeta.\n" +
                        "Descargalo desde https://jmautoclick.com",
                        "Archivo no encontrado",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error
                    );
                }
            } catch (Exception ex) {
                MessageBox.Show("Error al iniciar JMAutoClick: " + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            Application.Exit();
        }
    }
}
