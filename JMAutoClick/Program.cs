using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Management;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Linq;
using System.Globalization;

namespace JMAutoClick
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            // Single-instance guard: kill any zombie/previous instances first
            try {
                var current = Process.GetCurrentProcess();
                foreach (var p in Process.GetProcessesByName(current.ProcessName)) {
                    if (p.Id != current.Id) { try { p.Kill(); p.WaitForExit(2000); } catch { } }
                }
            } catch { }

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                MessageBox.Show(e.ExceptionObject.ToString(), "FATAL ERROR");
            };
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            
            try {
                RunApp();
            } catch (Exception ex) {
                MessageBox.Show(ex.ToString(), "MAIN ERROR");
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void RunApp()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    public class MainForm : Form
    {
        public static api KeyAuthApp = new api(
            name: "JM Auto Clicker",
            ownerid: "BjnJbgdWYA",
            version: "1.0"
        );

        // --- WIN API IMPORTS ---
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int X, int Y);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT lpPoint);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern short VkKeyScan(char ch);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint uCode, uint uMapType);
        [DllImport("user32.dll")] private static extern void mouse_event(uint dwFlags, int dx, int dy, int dwData, int dwExtraInfo);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
        const uint MOUSEEVENTF_WHEEL = 0x0800;

        const int HOTKEY_ID_ADD = 1;
        const int HOTKEY_ID_START = 2;
        const int HT_CAPTION = 0x2;
        const int WM_NCLBUTTONDOWN = 0xA1;
        [DllImport("user32.dll")] public static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();

        // --- UI CONTROLS ---
        private Panel topBar;
        private Label lblTitle, lblLicenseStatus;
        private Label lblAccion, lblDelay, lblReps, lblHotAdd, lblHotStart;
        private ListView list;
        private ComboBox cmbAccion;
        private NumericUpDown numDelay, numReps;
        private TextBox txtHotkeyAdd, txtHotkeyStart;
        private Button startButton, stopButton, btnLicense, btnAdd, btnDel, btnDelAll, btnUp, btnDown, btnSave, btnLoad, btnLang;
        private CheckBox chkHuman, chkDriver;
        private NotifyIcon trayIcon;
        private Random rnd = new Random();
        private InterceptionManager driverManager = new InterceptionManager();
        private bool _suppressDriverCheck = false;
        private CheckBox chkGhostMode;
        private GhostOverlay ghostOverlay;
        
        // --- STATE & ENGINE ---
        private CancellationTokenSource cts;
        private volatile bool running = false;
        private Keys keyAdd = Keys.F5;
        private Keys keyStart = Keys.F6;
        private string configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JMAutoClick", "actions.json");
        private string licensePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JMAutoClick", "lic.dat");
        private string langSetPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JMAutoClick", "lang.dat");
        private string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JMAutoClick", "settings.dat");
        private List<Dictionary<string, string>> clipboard = new List<Dictionary<string, string>>();

        // --- LICENSE SYSTEM ---
        private bool isPro = false;
        private string hwid = "";
        private string currentSerial = "";
        private DateTime proExpDate;

        // --- MULTI-LANG ---
        private string currentLang = "ES";
        private string[] baseActions = {
            "Click izquierdo","Click derecho","Doble Click izquierdo","Doble Click derecho",
            "Scroll arriba","Scroll abajo",
            "Enter","Ctrl","Shift","Tab","Esc","Alt","Alt+Tab",
            "Flecha arriba","Flecha abajo","Flecha derecha","Flecha izquierda",
            "Espacio","+","-","Delete","Retroceso","Inicio","Fin","Re Pág","Av Pág",
            "Ctrl+C","Ctrl+V","Ctrl+X","Ctrl+Z","Ctrl+Y","Ctrl+A","Ctrl+S",
            "F1","F2","F3","F4","F7","F8","F9","F10","F11","F12",
            "A","B","C","D","E","F","G","H","I","J","K","L","M","N","O","P","Q","R","S","T","U","V","W","X","Y","Z",
            "0","1","2","3","4","5","6","7","8","9",
            "Color Guard"
        };
        private static Dictionary<string, Dictionary<string, string>> langDict = new Dictionary<string, Dictionary<string, string>> {
            {"EN", new Dictionary<string,string>{ {"Acción:", "Action:"}, {"Acción", "Action"}, {"Retroceso", "Backspace"}, {"Inicio", "Home"}, {"Fin", "End"}, {"Re Pág", "Page Up"}, {"Av Pág", "Page Down"}, {"Demora (ms):", "Delay (ms):"}, {"Reps (0=Inf):", "Reps (0=Inf):"}, {"Tecla Agregar:", "Add Key:"}, {"Tecla Iniciar:", "Start Key:"}, {"Agregar Acción", "Add Action"}, {"Borrar", "Delete"}, {"Borrar Todo", "Clear All"}, {"Subir", "Move Up"}, {"Bajar", "Move Down"}, {"Guardar", "Save"}, {"Cargar", "Load"}, {"INICIAR", "START"}, {"DETENER", "STOP"}, {"Activar PRO", "Activate PRO"}, {"PRO Activado", "PRO Activated"}, {"Nº", "#"}, {"Demora", "Delay"}, {"Click izquierdo", "Left Click"}, {"Click derecho", "Right Click"}, {"Doble Click izquierdo", "Double Left Click"}, {"Doble Click derecho", "Double Right Click"}, {"Scroll arriba", "Scroll Up"}, {"Scroll abajo", "Scroll Down"}, {"Flecha arriba", "Up Arrow"}, {"Flecha abajo", "Down Arrow"}, {"Flecha derecha", "Right Arrow"}, {"Flecha izquierda", "Left Arrow"}, {"Espacio", "Space"}, {"Modificar Demora Seleccionadas", "Edit Selected Delays"}, {"Movimiento Natural", "Natural Movement"}, {"Instalar Drivers", "Install Drivers"}, {"Tu ID de Hardware es:\n", "Your Hardware ID:\n"}, {"Ingresa tu SERIAL:", "Enter your SERIAL:"}, {"Ya tienes instalada la versión más reciente", "You already have the latest version"}, {"Actualizador", "Updater"}, {"Actualización Disponible", "Update Available"}, {"Tu licencia PRO está activa.", "Your PRO license is active."}, {"Expira: ", "Expires: "}, {"Ingresa la nueva demora en ms (ej: 1000):", "New delay in ms (e.g. 1000):"} }},
            {"FR", new Dictionary<string,string>{ {"Acción:", "Action:"}, {"Acción", "Action"}, {"Retroceso", "Retour arrière"}, {"Inicio", "Origine"}, {"Fin", "Fin"}, {"Re Pág", "Page préc."}, {"Av Pág", "Page suiv."}, {"Demora (ms):", "Délai (ms):"}, {"Reps (0=Inf):", "Rép (0=Inf):"}, {"Tecla Agregar:", "Touche Ajouter:"}, {"Tecla Iniciar:", "Touche Démarrer:"}, {"Agregar Acción", "Ajouter l'action"}, {"Borrar", "Supprimer"}, {"Borrar Todo", "Tout supprimer"}, {"Subir", "Monter"}, {"Bajar", "Descendre"}, {"Guardar", "Sauvegarder"}, {"Cargar", "Charger"}, {"INICIAR", "DÉMARRER"}, {"DETENER", "ARRÊTER"}, {"Activar PRO", "Activer PRO"}, {"PRO Activado", "PRO Activé"}, {"Nº", "Nº"}, {"Demora", "Délai"}, {"Click izquierdo", "Clic gauche"}, {"Click derecho", "Clic droit"}, {"Doble Click izquierdo", "Double clic gauche"}, {"Doble Click derecho", "Double clic droit"}, {"Scroll arriba", "Défiler vers le haut"}, {"Scroll abajo", "Défiler vers le bas"}, {"Flecha arriba", "Flèche haut"}, {"Flecha abajo", "Flèche bas"}, {"Flecha derecha", "Flèche droite"}, {"Flecha izquierda", "Flèche gauche"}, {"Espacio", "Espace"}, {"Modificar Demora Seleccionadas", "Modifier délais sélect."}, {"Movimiento Natural", "Mouvement naturel"}, {"Instalar Drivers", "Installer pilotes"}, {"Tu ID de Hardware es:\n", "Votre ID matériel est:\n"}, {"Ingresa tu SERIAL:", "Entrez votre SERIAL:"}, {"Ya tienes instalada la versión más reciente", "Vous avez déjà la dernière version"}, {"Actualizador", "Mise à jour"}, {"Actualización Disponible", "Mise à jour disponible"}, {"Tu licencia PRO está activa.", "Votre licence PRO est active."}, {"Expira: ", "Expire le: "}, {"Ingresa la nueva demora en ms (ej: 1000):", "Nouveau délai en ms (ex.: 1000):"} }},
            {"IT", new Dictionary<string,string>{ {"Acción:", "Azione:"}, {"Acción", "Azione"}, {"Retroceso", "Backspace"}, {"Inicio", "Home"}, {"Fin", "Fine"}, {"Re Pág", "Pag. su"}, {"Av Pág", "Pag. giù"}, {"Demora (ms):", "Ritardo (ms):"}, {"Reps (0=Inf):", "Rip (0=Inf):"}, {"Tecla Agregar:", "Tasto Aggiungi:"}, {"Tecla Iniciar:", "Tasto Avvia:"}, {"Agregar Acción", "Aggiungi azione"}, {"Borrar", "Elimina"}, {"Borrar Todo", "Cancella tutto"}, {"Subir", "Su"}, {"Bajar", "Giù"}, {"Guardar", "Salva"}, {"Cargar", "Carica"}, {"INICIAR", "AVVIA"}, {"DETENER", "FERMA"}, {"Activar PRO", "Attiva PRO"}, {"PRO Activado", "PRO Attivato"}, {"Nº", "Nº"}, {"Demora", "Ritardo"}, {"Click izquierdo", "Clic sinistro"}, {"Click derecho", "Clic destro"}, {"Doble Click izquierdo", "Doppio clic sinistro"}, {"Doble Click derecho", "Doppio clic destro"}, {"Scroll arriba", "Scorrimento su"}, {"Scroll abajo", "Scorrimento giù"}, {"Flecha arriba", "Freccia su"}, {"Flecha abajo", "Freccia giù"}, {"Flecha derecha", "Freccia destra"}, {"Flecha izquierda", "Freccia sinistra"}, {"Espacio", "Spazio"}, {"Modificar Demora Seleccionadas", "Modifica ritardi sel."}, {"Movimiento Natural", "Movimento naturale"}, {"Instalar Drivers", "Installa driver"}, {"Tu ID de Hardware es:\n", "Il tuo ID hardware è:\n"}, {"Ingresa tu SERIAL:", "Inserisci il SERIAL:"}, {"Ya tienes instalada la versión más reciente", "Hai già la versione più recente"}, {"Actualizador", "Aggiornamento"}, {"Actualización Disponible", "Aggiornamento disponibile"}, {"Tu licencia PRO está activa.", "La tua licenza PRO è attiva."}, {"Expira: ", "Scade il: "}, {"Ingresa la nueva demora en ms (ej: 1000):", "Nuovo ritardo in ms (es.: 1000):"} }},
            {"DE", new Dictionary<string,string>{ {"Acción:", "Aktion:"}, {"Acción", "Aktion"}, {"Retroceso", "Rücktaste"}, {"Inicio", "Pos1"}, {"Fin", "Ende"}, {"Re Pág", "Bild auf"}, {"Av Pág", "Bild ab"}, {"Demora (ms):", "Verzögerung (ms):"}, {"Reps (0=Inf):", "Wdh (0=Inf):"}, {"Tecla Agregar:", "Taste Hinzuf.:"}, {"Tecla Iniciar:", "Taste Start:"}, {"Agregar Acción", "Aktion hinzufügen"}, {"Borrar", "Löschen"}, {"Borrar Todo", "Alles löschen"}, {"Subir", "Nach oben"}, {"Bajar", "Nach unten"}, {"Guardar", "Speichern"}, {"Cargar", "Laden"}, {"INICIAR", "STARTEN"}, {"DETENER", "STOPPEN"}, {"Activar PRO", "PRO aktivieren"}, {"PRO Activado", "PRO aktiviert"}, {"Nº", "Nr."}, {"Demora", "Verzög."}, {"Click izquierdo", "Linksklick"}, {"Click derecho", "Rechtsklick"}, {"Doble Click izquierdo", "Doppelklick links"}, {"Doble Click derecho", "Doppelklick rechts"}, {"Scroll arriba", "Scrollen hoch"}, {"Scroll abajo", "Scrollen runter"}, {"Flecha arriba", "Pfeil hoch"}, {"Flecha abajo", "Pfeil runter"}, {"Flecha derecha", "Pfeil rechts"}, {"Flecha izquierda", "Pfeil links"}, {"Espacio", "Leertaste"}, {"Modificar Demora Seleccionadas", "Ausgewählte Verzög. ändern"}, {"Movimiento Natural", "Natürliche Bewegung"}, {"Instalar Drivers", "Treiber installieren"}, {"Tu ID de Hardware es:\n", "Deine Hardware-ID:\n"}, {"Ingresa tu SERIAL:", "Gib deine SERIAL ein:"}, {"Ya tienes instalada la versión más reciente", "Du hast bereits die neueste Version"}, {"Actualizador", "Updater"}, {"Actualización Disponible", "Update verfügbar"}, {"Tu licencia PRO está activa.", "Deine PRO-Lizenz ist aktiv."}, {"Expira: ", "Läuft ab: "}, {"Ingresa la nueva demora en ms (ej: 1000):", "Neue Verzögerung in ms (z.B. 1000):"} }},
            {"BR", new Dictionary<string,string>{ {"Acción:", "Ação:"}, {"Acción", "Ação"}, {"Retroceso", "Backspace"}, {"Inicio", "Início"}, {"Fin", "Fim"}, {"Re Pág", "Pág. Acima"}, {"Av Pág", "Pág. Abaixo"}, {"Demora (ms):", "Atraso (ms):"}, {"Reps (0=Inf):", "Reps (0=Inf):"}, {"Tecla Agregar:", "Tecla Adicionar:"}, {"Tecla Iniciar:", "Tecla Iniciar:"}, {"Agregar Acción", "Adicionar Ação"}, {"Borrar", "Apagar"}, {"Borrar Todo", "Apagar Tudo"}, {"Subir", "Subir"}, {"Bajar", "Descer"}, {"Guardar", "Salvar"}, {"Cargar", "Carregar"}, {"INICIAR", "INICIAR"}, {"DETENER", "PARAR"}, {"Activar PRO", "Ativar PRO"}, {"PRO Activado", "PRO Ativado"}, {"Nº", "Nº"}, {"Demora", "Atraso"}, {"Click izquierdo", "Clique esquerdo"}, {"Click derecho", "Clique direito"}, {"Doble Click izquierdo", "Clique duplo esquerdo"}, {"Doble Click derecho", "Clique duplo direito"}, {"Scroll arriba", "Rolar para cima"}, {"Scroll abajo", "Rolar para baixo"}, {"Flecha arriba", "Seta acima"}, {"Flecha abajo", "Seta abaixo"}, {"Flecha derecha", "Seta direita"}, {"Flecha izquierda", "Seta esquerda"}, {"Espacio", "Espaço"}, {"Modificar Demora Seleccionadas", "Editar atrasos selecionados"}, {"Movimiento Natural", "Movimento Natural"}, {"Instalar Drivers", "Instalar Drivers"}, {"Tu ID de Hardware es:\n", "Seu ID de Hardware é:\n"}, {"Ingresa tu SERIAL:", "Digite seu SERIAL:"}, {"Ya tienes instalada la versión más reciente", "Você já tem a versão mais recente"}, {"Actualizador", "Atualizador"}, {"Actualización Disponible", "Atualização Disponível"}, {"Tu licencia PRO está activa.", "Sua licença PRO está ativa."}, {"Expira: ", "Expira: "}, {"Ingresa la nueva demora en ms (ej: 1000):", "Digite o novo atraso em ms (ex.: 1000):"} }},
            {"ZH", new Dictionary<string,string>{ {"Acción:", "操作:"}, {"Acción", "操作"}, {"Retroceso", "退格键"}, {"Inicio", "Home键"}, {"Fin", "End键"}, {"Re Pág", "Page Up"}, {"Av Pág", "Page Down"}, {"Demora (ms):", "延迟 (ms):"}, {"Reps (0=Inf):", "重复次数:"}, {"Tecla Agregar:", "添加键:"}, {"Tecla Iniciar:", "开始键:"}, {"Agregar Acción", "添加操作"}, {"Borrar", "删除"}, {"Borrar Todo", "全部删除"}, {"Subir", "上移"}, {"Bajar", "下移"}, {"Guardar", "保存"}, {"Cargar", "加载"}, {"INICIAR", "开始"}, {"DETENER", "停止"}, {"Activar PRO", "激活 PRO"}, {"PRO Activado", "PRO 已激活"}, {"Nº", "编号"}, {"Demora", "延迟"}, {"Click izquierdo", "左键单击"}, {"Click derecho", "右键单击"}, {"Doble Click izquierdo", "左键双击"}, {"Doble Click derecho", "右键双击"}, {"Scroll arriba", "向上滚动"}, {"Scroll abajo", "向下滚动"}, {"Flecha arriba", "上箭头"}, {"Flecha abajo", "下箭头"}, {"Flecha derecha", "右箭头"}, {"Flecha izquierda", "左箭头"}, {"Espacio", "空格键"}, {"Modificar Demora Seleccionadas", "编辑选定延迟"}, {"Movimiento Natural", "自然移动"}, {"Instalar Drivers", "安装驱动"}, {"Tu ID de Hardware es:\n", "您的硬件ID:\n"}, {"Ingresa tu SERIAL:", "输入序列号:"}, {"Ya tienes instalada la versión más reciente", "您已安装最新版本"}, {"Actualizador", "更新程序"}, {"Actualización Disponible", "有可用更新"}, {"Tu licencia PRO está activa.", "PRO许可证已激活。"}, {"Expira: ", "到期: "}, {"Ingresa la nueva demora en ms (ej: 1000):", "输入新延迟(ms)(例: 1000):"} }},
            {"RU", new Dictionary<string,string>{ {"Acción:", "Действие:"}, {"Acción", "Действие"}, {"Retroceso", "Backspace"}, {"Inicio", "Home"}, {"Fin", "End"}, {"Re Pág", "Page Up"}, {"Av Pág", "Page Down"}, {"Demora (ms):", "Задержка (мс):"}, {"Reps (0=Inf):", "Повторы:"}, {"Tecla Agregar:", "Кнопка добав.:"}, {"Tecla Iniciar:", "Кнопка старт:"}, {"Agregar Acción", "Добавить действие"}, {"Borrar", "Удалить"}, {"Borrar Todo", "Удалить всё"}, {"Subir", "Вверх"}, {"Bajar", "Вниз"}, {"Guardar", "Сохранить"}, {"Cargar", "Загрузить"}, {"INICIAR", "СТАРТ"}, {"DETENER", "СТОП"}, {"Activar PRO", "Активировать PRO"}, {"PRO Activado", "PRO Активирован"}, {"Nº", "№"}, {"Demora", "Задержка"}, {"Click izquierdo", "Клик (левая)"}, {"Click derecho", "Клик (правая)"}, {"Doble Click izquierdo", "Двойной клик (лев.)"}, {"Doble Click derecho", "Двойной клик (пр.)"}, {"Scroll arriba", "Прокрутка вверх"}, {"Scroll abajo", "Прокрутка вниз"}, {"Flecha arriba", "Стрелка вверх"}, {"Flecha abajo", "Стрелка вниз"}, {"Flecha derecha", "Стрелка вправо"}, {"Flecha izquierda", "Стрелка влево"}, {"Espacio", "Пробел"}, {"Modificar Demora Seleccionadas", "Изменить задержку"}, {"Movimiento Natural", "Естественное движение"}, {"Instalar Drivers", "Установить драйверы"}, {"Tu ID de Hardware es:\n", "Ваш Hardware ID:\n"}, {"Ingresa tu SERIAL:", "Введите SERIAL:"}, {"Ya tienes instalada la versión más reciente", "У вас уже последняя версия"}, {"Actualizador", "Обновление"}, {"Actualización Disponible", "Доступно обновление"}, {"Tu licencia PRO está activa.", "Ваша PRO-лицензия активна."}, {"Expira: ", "Истекает: "}, {"Ingresa la nueva demora en ms (ej: 1000):", "Новая задержка в мс (напр.: 1000):"} }}
        };
        private string T(string k) { if (langDict.ContainsKey(currentLang) && langDict[currentLang].ContainsKey(k)) return langDict[currentLang][k]; return k; }

        public MainForm()
        {
            ghostOverlay = new GhostOverlay();
            Directory.CreateDirectory(Path.GetDirectoryName(configPath));
            
            // Language Selection First Boot
            if (File.Exists(langSetPath)) currentLang = File.ReadAllText(langSetPath);
            else {
                Form langForm = new Form() { Width = 300, Height = 150, StartPosition = FormStartPosition.CenterScreen, Text = "Language / Idioma", FormBorderStyle = FormBorderStyle.FixedDialog, BackColor=Color.FromArgb(40,40,40), ForeColor=Color.White };
                ComboBox cb = new ComboBox { Location = new Point(50, 30), Width = 180, DropDownStyle = ComboBoxStyle.DropDownList, BackColor=Color.FromArgb(60,60,60), ForeColor=Color.White };
                cb.Items.AddRange(new string[] { "ES - Español", "EN - English", "FR - Français", "IT - Italiano", "DE - Deutsch", "BR - Português (BR)", "ZH - 中文", "RU - Русский" });
                cb.SelectedIndex = 0;
                Button btnOk = new Button { Text = "OK", Location = new Point(100, 70), DialogResult = DialogResult.OK, FlatStyle=FlatStyle.Flat, BackColor=Color.FromArgb(0,180,100) };
                btnOk.FlatAppearance.BorderSize = 0;
                langForm.Controls.Add(cb); langForm.Controls.Add(btnOk);
                if (langForm.ShowDialog() == DialogResult.OK) {
                    currentLang = cb.SelectedItem.ToString().Substring(0, 2);
                    File.WriteAllText(langSetPath, currentLang);
                }
            }

            // --- Custom Dark UI Setup ---
            FormBorderStyle = FormBorderStyle.None;
            Size = new Size(820, 600);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(30,30,30);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9);
            try { Icon = new Icon("JMCLICK.ico"); } catch { }

            // Title Bar
            topBar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Color.FromArgb(45, 45, 48) };
            topBar.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0); } };
            Controls.Add(topBar);

            try { 
                var logo = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                this.Icon = logo;
                PictureBox pbLogo = new PictureBox { Image = logo.ToBitmap(), Size = new Size(24, 24), Location = new Point(10, 8), SizeMode = PictureBoxSizeMode.Zoom };
                pbLogo.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0); } };
                topBar.Controls.Add(pbLogo);
            } catch { }

            lblTitle = new Label { Text = isPro ? "JM Auto Clicker - PRO Version" : "JM Auto Clicker - LITE Version", ForeColor = Color.FromArgb(0, 200, 255), Font = new Font("Segoe UI", 11, FontStyle.Bold), Location = new Point(40,10), AutoSize = true };
            lblTitle.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0); } }; 
            topBar.Controls.Add(lblTitle);
            
            btnLang = new Button { Text = "🌍 " + currentLang, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(0, 122, 204), Size = new Size(60, 40), Location = new Point(Width - 140, 0), Cursor = Cursors.Hand };
            btnLang.FlatAppearance.BorderSize = 0;
            var menuLang = new ContextMenuStrip();
            foreach (string l in new[] { "ES", "EN", "FR", "IT", "DE", "BR", "ZH", "RU" }) {
                menuLang.Items.Add(l).Click += (s, e) => { currentLang = l; File.WriteAllText(langSetPath, currentLang); ApplyTranslation(); };
            }
            btnLang.Click += (s, e) => menuLang.Show(btnLang, new Point(0, btnLang.Height));
            topBar.Controls.Add(btnLang);

            Button btnUpdate = new Button { Text = "🔄", FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(45, 45, 48), Size = new Size(40, 40), Location = new Point(Width - 180, 0), Cursor = Cursors.Hand };
            btnUpdate.FlatAppearance.BorderSize = 0;
            btnUpdate.Click += (s, e) => { Task.Run(async () => { await CheckUpdate(true); }); };
            topBar.Controls.Add(btnUpdate);

            btnInfo = new Button { Text = "ℹ", FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(45, 45, 48), Size = new Size(40, 40), Location = new Point(Width - 260, 0), Cursor = Cursors.Hand, Font = new Font("Segoe UI", 12, FontStyle.Bold) };
            btnInfo.FlatAppearance.BorderSize = 0;
            btnInfo.Click += (s, e) => {
                var dlgInfo = new Form { Text = "JM Auto Clicker v" + AppVersion, Size = new Size(420, 260), StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, BackColor = Color.FromArgb(35,35,35), ForeColor = Color.White, Font = new Font("Segoe UI", 9) };
                var lblInfo = new Label { Text = $"JM Auto Clicker v{AppVersion}\n\nCreado por JM\nContacto: jm@jmautoclick.com\n\n🔑 Licencias PRO:", Location = new Point(15,15), AutoSize = true };
                var lnkWhop = new LinkLabel { Text = "whop.com/joined/jm-auto-clicker", Location = new Point(15, 130), AutoSize = true, LinkColor = Color.FromArgb(0,200,255) };
                lnkWhop.Click += (s2,e2) => { try { Process.Start(new ProcessStartInfo("https://whop.com/joined/jm-auto-clicker/") { UseShellExecute = true }); } catch {} };
                var btnOkInfo = new Button { Text = "OK", Location = new Point(310, 180), Size = new Size(80, 30), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0,180,100), ForeColor = Color.White, DialogResult = DialogResult.OK };
                btnOkInfo.FlatAppearance.BorderSize = 0;
                foreach (Control c in new Control[] { lblInfo, lnkWhop, btnOkInfo }) dlgInfo.Controls.Add(c);
                dlgInfo.ShowDialog();
            };
            topBar.Controls.Add(btnInfo);

            btnTheme = new Button { Text = "🌙", FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(45, 45, 48), Size = new Size(40, 40), Location = new Point(Width - 220, 0), Cursor = Cursors.Hand };
            btnTheme.FlatAppearance.BorderSize = 0;
            btnTheme.Click += (s, e) => { isDark = !isDark; ApplyTheme(); };
            topBar.Controls.Add(btnTheme);

            Button btnMin = new Button { Text = "-", FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(60, 60, 60), Size = new Size(40,40), Location = new Point(Width - 80, 0), Cursor = Cursors.Hand };
            btnMin.FlatAppearance.BorderSize = 0;
            btnMin.Click += (s, e) => WindowState = FormWindowState.Minimized;
            topBar.Controls.Add(btnMin);

            Button btnClose = new Button { Text = "X", FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(200, 50, 50), Size = new Size(40,40), Location = new Point(Width - 40, 0), Cursor = Cursors.Hand };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => Close();
            topBar.Controls.Add(btnClose);

            // Controls
            int pY = 60;
            lblAccion = new Label { Location = new Point(20, pY+2), AutoSize = true, ForeColor = Color.LightGray };
            Controls.Add(lblAccion);
            cmbAccion = new ComboBox { Location = new Point(85, pY), Width = 140, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(50,50,50), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            Controls.Add(cmbAccion);

            lblDelay = new Label { Location = new Point(235, pY+2), AutoSize = true, ForeColor = Color.LightGray };
            Controls.Add(lblDelay);
            numDelay = new NumericUpDown { Location = new Point(325, pY), Width = 70, Minimum = 0, Maximum = 60000, Value = 1000, BackColor = Color.FromArgb(50,50,50), ForeColor = Color.White };
            Controls.Add(numDelay);

            lblHotAdd = new Label { Location = new Point(410, pY-10), AutoSize = true, ForeColor = Color.LightGray, Font = new Font("Segoe UI", 8) };
            Controls.Add(lblHotAdd);
            txtHotkeyAdd = new TextBox { Text = "F5", Location = new Point(410, pY+8), Width = 80, ReadOnly = true, BackColor = Color.FromArgb(70,70,70), ForeColor = Color.SpringGreen, TextAlign = HorizontalAlignment.Center };
            txtHotkeyAdd.KeyDown += (s,e) => { keyAdd = e.KeyCode; txtHotkeyAdd.Text = e.KeyCode.ToString(); RegisterHotkeys(); e.SuppressKeyPress=true; };
            Controls.Add(txtHotkeyAdd);

            lblHotStart = new Label { Location = new Point(510, pY-10), AutoSize = true, ForeColor = Color.LightGray, Font = new Font("Segoe UI", 8) };
            Controls.Add(lblHotStart);
            txtHotkeyStart = new TextBox { Text = "F6", Location = new Point(510, pY+8), Width = 80, ReadOnly = true, BackColor = Color.FromArgb(70,70,70), ForeColor = Color.SpringGreen, TextAlign = HorizontalAlignment.Center };
            txtHotkeyStart.KeyDown += (s,e) => { keyStart = e.KeyCode; txtHotkeyStart.Text = e.KeyCode.ToString(); RegisterHotkeys(); e.SuppressKeyPress=true; };
            Controls.Add(txtHotkeyStart);
            
            lblReps = new Label { Location = new Point(90, pY+40), AutoSize = true, ForeColor = Color.LightGray };
            Controls.Add(lblReps);
            numReps = new NumericUpDown { Location = new Point(185, pY+38), Width = 60, Minimum = 0, Maximum = 99999, Value = 0, BackColor = Color.FromArgb(50,50,50), ForeColor = Color.White };
            Controls.Add(numReps);

            // Action List
            list = new ListView {
                Location = new Point(20, pY+70), Size = new Size(600, 420), View = View.Details, 
                FullRowSelect = true, GridLines = false, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                BackColor = Color.FromArgb(40,40,40), ForeColor = Color.White, HideSelection=false
            };
            list.Columns.Add("Nº", 40);
            list.Columns.Add("Acción", 140);
            list.Columns.Add("X", 80);
            list.Columns.Add("Y", 80);
            list.Columns.Add("Demora", 100);
            list.KeyDown += List_KeyDown;
            Controls.Add(list);
            
            // Buttons Lateral
            int bX = 640;
            int bY = pY+70;
            btnAdd = NewFlatBtn("", bX, bY, (s, e) => AddAction(), Color.FromArgb(0, 122, 204)); Controls.Add(btnAdd);
            btnDel = NewFlatBtn("", bX, bY+=40, (s, e) => DeleteSelected(), Color.FromArgb(60,60,60)); Controls.Add(btnDel);
            btnDelAll = NewFlatBtn("", bX, bY+=40, (s, e) => { list.Items.Clear(); SaveActions(); }, Color.DarkRed); Controls.Add(btnDelAll);
            btnUp = NewFlatBtn("", bX, bY+=40, (s, e) => MoveSelected(-1), Color.FromArgb(60,60,60)); Controls.Add(btnUp);
            btnDown = NewFlatBtn("", bX, bY+=40, (s, e) => MoveSelected(1), Color.FromArgb(60,60,60)); Controls.Add(btnDown);
            btnSave = NewFlatBtn("", bX, bY+=40, (s, e) => SaveScriptToFile(), Color.OliveDrab); Controls.Add(btnSave);
            btnLoad = NewFlatBtn("", bX, bY+=40, (s, e) => LoadScriptFromFile(), Color.OliveDrab); Controls.Add(btnLoad);
            
            startButton = NewFlatBtn("", bX, bY+=40, (s, e) => StartActions(), Color.FromArgb(0, 180, 100)); Controls.Add(startButton);
            stopButton = NewFlatBtn("", bX, bY+=40, (s, e) => StopActions(), Color.FromArgb(200, 50, 50)); Controls.Add(stopButton);

            btnLicense = NewFlatBtn("", bX, bY+=50, (s, e) => ShowLicenseDialog(), Color.Goldenrod);
            Controls.Add(btnLicense);

            chkHuman = new CheckBox { Text = T("Movimiento Natural"), AutoSize = true, Location = new Point(265, pY + 38), ForeColor = Color.LightGreen, Cursor = Cursors.Hand };
            Controls.Add(chkHuman);

            chkGhostMode = new CheckBox { Text = "👻 Ghost Mode", AutoSize = true, Location = new Point(410, pY + 38), ForeColor = Color.FromArgb(255, 100, 100), Cursor = Cursors.Hand };
            Controls.Add(chkGhostMode);
            
            chkDriver = new CheckBox { Text = T("Instalar Drivers"), AutoSize = true, Location = new Point(530, pY + 38), ForeColor = Color.LightSalmon, Cursor = Cursors.Hand };
            EventHandler driverCheckHandler = null;
            driverCheckHandler = (s, e) => {
                if (chkDriver.Checked && !_suppressDriverCheck) {
                    if (!driverManager.IsAvailable) {
                        // Driver not detected — offer install but KEEP checkbox checked
                        // (may just need a reboot if already installed)
                        if (MessageBox.Show(T("¡El driver virtual de hardware no está activado!\n\n¿Quieres que el programa lo descargue e instale automáticamente ahora? (Requerirá permisos de administrador y reiniciar tu PC al finalizar).\n\nSi ya lo instalaste antes, simplemente reiniciá tu PC."), T("Instalar Driver Auto-Clicker"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) {
                            Task.Run(async () => { await InstallDriverSilently(); });
                        }
                        // Do NOT uncheck — user may have already installed and just needs reboot
                    }
                }
                SaveSettings();
            };
            chkDriver.CheckedChanged += driverCheckHandler;
            chkHuman.CheckedChanged += (s, e) => {
                if (chkHuman.Checked) chkGhostMode.Checked = false;
                SaveSettings();
            };
            chkGhostMode.CheckedChanged += (s, e) => {
                if (chkGhostMode.Checked) chkHuman.Checked = false;
                SaveSettings();
            };
            Controls.Add(chkDriver);

            lblLicenseStatus = new Label { Location = new Point(20, pY+500), AutoSize = true, ForeColor = Color.Orange, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            Controls.Add(lblLicenseStatus);
            
            ApplyTranslation();
            LoadActions();
            LoadSettings();

            // Tray Icon
            trayIcon = new NotifyIcon {
                Text = "JM Auto Clicker v" + AppVersion,
                Icon = this.Icon ?? SystemIcons.Application,
                Visible = true
            };
            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Abrir").Click += (s, e) => { Show(); WindowState = FormWindowState.Normal; Activate(); };
            trayMenu.Items.Add("-");
            trayMenu.Items.Add("Salir").Click += (s, e) => { trayIcon.Visible = false; Application.Exit(); };
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.DoubleClick += (s, e) => { Show(); WindowState = FormWindowState.Normal; Activate(); };
            
            FormClosing += (s, e) => {
                UnregisterHotkeys(); StopActions();
                trayIcon.Visible = false;
                ghostOverlay.Deact(); ghostOverlay.Dispose();
            };
            
            SizeChanged += (s, e) => {
                if (WindowState == FormWindowState.Minimized) { Hide(); }
            };

            // Click list item -> populate edit fields for easy modification
            list.SelectedIndexChanged += (s, e) => {
                if (list.SelectedItems.Count == 1) {
                    var it = list.SelectedItems[0];
                    string act = it.Tag?.ToString() ?? "";
                    int idx = Array.IndexOf(baseActions, act);
                    if (idx >= 0 && idx < cmbAccion.Items.Count) cmbAccion.SelectedIndex = idx;
                    if (int.TryParse(it.SubItems[4].Text, out int d)) numDelay.Value = Math.Min(numDelay.Maximum, Math.Max(0, d));
                }
            };

            hwid = GenerateHWID();
            CheckLicenseLocalQuick();
            Task.Run(async () => { await CheckLicenseOnlineBG(); });
            Task.Run(async () => { await CheckUpdate(); });
        }

        private async Task InstallDriverSilently()
        {
            Invoke((MethodInvoker)delegate { lblTitle.Text = "Descargando e Instalando Driver de Hardware..."; chkDriver.Enabled = false; });
            try {
                string tempDir = Path.Combine(Path.GetTempPath(), "JMDriverInstall");
                string tempZip = Path.Combine(tempDir, "driver.zip");

                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                Directory.CreateDirectory(tempDir);

                using (var client = new HttpClient()) {
                    var response = await client.GetAsync("https://github.com/oblitum/Interception/releases/download/v1.0.1/Interception.zip");
                    response.EnsureSuccessStatusCode();
                    using (var fs = new FileStream(tempZip, FileMode.Create)) {
                        await response.Content.CopyToAsync(fs);
                    }
                }

                ZipFile.ExtractToDirectory(tempZip, tempDir);

                // Copiar la DLL a la carpeta principal del bot
                string dllOrigen = Path.Combine(tempDir, "Interception", "library", "x86", "interception.dll");
                string dllDestino = Path.Combine(Application.StartupPath, "interception.dll");
                if (File.Exists(dllOrigen) && !File.Exists(dllDestino)) {
                    File.Copy(dllOrigen, dllDestino);
                }

                // Correr el instalador oficial con permisos admin
                string installerPath = Path.Combine(tempDir, "Interception", "command line installer", "install-interception.exe");
                ProcessStartInfo startInfo = new ProcessStartInfo(installerPath) {
                    Arguments = "/install",
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true
                };

                using (Process p = Process.Start(startInfo)) {
                    p.WaitForExit();
                }

                Invoke((MethodInvoker)delegate { MessageBox.Show("¡Driver de Hardware (Interception) instalado exitosamente en el Kernel de tu Windows!\n\nPara que Windows registre el cambio, **DEBES REINICIAR TU PC**. Luego de abrir nuevamente el JM Auto Clicker simplemente marca esta casilla.", "Instalación Exitosa", MessageBoxButtons.OK, MessageBoxIcon.Information); });

            } catch (Exception ex) {
                Invoke((MethodInvoker)delegate { MessageBox.Show("Error intentando descargar/instalar. Inténtalo ejecutando este programa como Administrador. Detalle: " + ex.Message, "Error Instalando Driver", MessageBoxButtons.OK, MessageBoxIcon.Error); });
            } finally {
                Invoke((MethodInvoker)delegate { lblTitle.Text = isPro ? "JM Auto Clicker - PRO Version" : "JM Auto Clicker - LITE Version"; chkDriver.Enabled = true; });
            }
        }

        private const string AppVersion = "1.2.65";
        private async Task CheckUpdate(bool manual = false)
        {
            try {
                using (HttpClient client = new HttpClient()) {
                    client.Timeout = TimeSpan.FromSeconds(10);
                    string urlAPI = "https://script.google.com/macros/s/AKfycbyjLN22dgPczxA2UlxAou229-gEzwI5hkw7kMO3rwxvIaHU6ASdUEDZMcagzQvtWJVy/exec?action=update";
                    string data = await client.GetStringAsync(urlAPI);
                    if (data.Contains("|")) {
                        string[] parts = data.Split('|');
                        string serverVersion = parts[0].Trim();
                        string downloadUrl = parts[1].Trim();
                        
                        if (!serverVersion.Contains(".")) serverVersion += ".0";
                        Version.TryParse(serverVersion, out Version sVer);
                        Version.TryParse(AppVersion, out Version cVer);
                        
                        if (sVer != null && cVer != null && sVer > cVer) {
                            Invoke((MethodInvoker)delegate {
                                if (MessageBox.Show($"¡Hay una nueva actualización disponible ({serverVersion})!\n\n¿Deseas instalarla automáticamente para seguir usando la aplicación?", T("Actualización Disponible"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) {
                                    Task.Run(async () => { await InstallUpdateAutomatically(downloadUrl); });
                                }
                            });
                        } else if (manual) {
                            Invoke((MethodInvoker)delegate { MessageBox.Show(T("Ya tienes instalada la versión más reciente") + $" ({AppVersion}).", T("Actualizador"), MessageBoxButtons.OK, MessageBoxIcon.Information); });
                        }
                    }
                }
            } catch { 
                if(manual) Invoke((MethodInvoker)delegate { MessageBox.Show("Error conectando con el servidor.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); });
            }
        }

        private async Task InstallUpdateAutomatically(string url)
        {
            bool wasPro = isPro;
            Invoke((MethodInvoker)delegate { lblTitle.Text = T("Descargando actualización... Espere..."); });
            try {
                string currentPath = Application.StartupPath;
                string newExe = Path.Combine(currentPath, "JMAutoClick_new.exe");
                string oldExe = Path.Combine(currentPath, "JMAutoClick.exe");
                string batPath = Path.Combine(currentPath, "update.bat");

                using (HttpClient c = new HttpClient()) {
                    c.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

                    // Preemptively add &confirm=t to bypass Google Drive virus warning page
                    string dlUrl = url;
                    if (dlUrl.Contains("drive.google.com") && !dlUrl.Contains("confirm="))
                        dlUrl += "&confirm=t";

                    var response = await c.GetAsync(dlUrl);
                    response.EnsureSuccessStatusCode();
                    
                    string contentType = response.Content.Headers.ContentType?.MediaType ?? "";
                    if (contentType.Contains("text/html"))
                    {
                        // Google showed warning page anyway — parse it to get confirm token
                        string html = await response.Content.ReadAsStringAsync();

                        // Try new Google Drive format (confirm=UUID format)
                        string finalUrl = null;
                        var confirmMatch = System.Text.RegularExpressions.Regex.Match(html, @"confirm=([0-9A-Za-z_\-]+)");
                        if (confirmMatch.Success) {
                            string fileId = System.Text.RegularExpressions.Regex.Match(dlUrl, @"[?&]id=([^&]+)").Groups[1].Value;
                            finalUrl = $"https://drive.google.com/uc?export=download&id={fileId}&confirm={confirmMatch.Groups[1].Value}";
                        } else {
                            // Old format: parse action form
                            string action = System.Text.RegularExpressions.Regex.Match(html, @"action=""([^""]+)""").Groups[1].Value;
                            string id2 = System.Text.RegularExpressions.Regex.Match(html, @"name=""id""\s*value=""([^""]+)""").Groups[1].Value;
                            string confirm2 = System.Text.RegularExpressions.Regex.Match(html, @"name=""confirm""\s*value=""([^""]+)""").Groups[1].Value;
                            string uuid = System.Text.RegularExpressions.Regex.Match(html, @"name=""uuid""\s*value=""([^""]+)""").Groups[1].Value;
                            if (!string.IsNullOrEmpty(action) && !string.IsNullOrEmpty(confirm2))
                                finalUrl = $"{action.Replace("&amp;", "&")}?id={id2}&export=download&confirm={confirm2}&uuid={uuid}";
                        }

                        if (finalUrl == null) throw new Exception("No se pudo obtener el link de confirmación de Google Drive.");
                        var res2 = await c.GetAsync(finalUrl);
                        res2.EnsureSuccessStatusCode();
                        using (var fs = new FileStream(newExe, FileMode.Create)) await res2.Content.CopyToAsync(fs);
                    }
                    else 
                    {
                        using (var fs = new FileStream(newExe, FileMode.Create))
                            await response.Content.CopyToAsync(fs);
                    }
                }

                
                string bat = "@echo off\r\n" +
                             "timeout /t 2 /nobreak > NUL\r\n" +
                             "del /f /q \"JMAutoClick.exe\"\r\n" +
                             "ren \"JMAutoClick_new.exe\" \"JMAutoClick.exe\"\r\n" +
                             "start \"\" \"JMAutoClick.exe\"\r\n" +
                             "del \"%~f0\"";
                File.WriteAllText(batPath, bat);
                
                ProcessStartInfo startInfo = new ProcessStartInfo(batPath) { 
                    WindowStyle = ProcessWindowStyle.Hidden, 
                    CreateNoWindow = true,
                    WorkingDirectory = currentPath
                };
                Process.Start(startInfo);
                
                Invoke((MethodInvoker)delegate { Application.Exit(); });
            } catch (Exception ex) {
                Invoke((MethodInvoker)delegate { 
                    lblTitle.Text = wasPro ? "JM Auto Clicker - PRO Version" : "JM Auto Clicker - LITE Version";
                    string msg = ex.Message.Contains("404") ? "El link de descarga en tu Google Sheet (celda H1) parece estar roto o el archivo de Google Drive no es público (404 Not Found)." : ex.Message;
                    MessageBox.Show("Error durante la actualización: " + msg, "Error actualizando", MessageBoxButtons.OK, MessageBoxIcon.Error); 
                });
            }
        }

        private Button btnTheme, btnInfo;
        private bool isDark = true;
        
        private void ApplyTheme()
        {
            Color bg = isDark ? Color.FromArgb(30, 30, 30) : Color.WhiteSmoke;
            Color fg = isDark ? Color.White : Color.Black;
            Color pan = isDark ? Color.FromArgb(45, 45, 48) : Color.White;
            Color btnG = isDark ? Color.FromArgb(60, 60, 60) : Color.LightGray;

            BackColor = bg;
            ForeColor = fg;
            topBar.BackColor = isDark ? Color.FromArgb(20, 20, 20) : Color.Gainsboro;
            lblTitle.ForeColor = isDark ? Color.FromArgb(0, 200, 255) : Color.Navy;

            Action<Control.ControlCollection> themeControls = null;
            themeControls = (controls) => {
                foreach (Control c in controls) {
                    if (c is Label) c.ForeColor = fg;
                    if (c is NumericUpDown n) { n.BackColor = pan; n.ForeColor = fg; }
                    if (c is ComboBox cb) { cb.BackColor = pan; cb.ForeColor = fg; }
                    if (c is ListView lv) { lv.BackColor = isDark ? Color.FromArgb(40,40,40) : Color.White; lv.ForeColor = fg; }
                    if (c is Button b) {
                        if (b.BackColor == Color.FromArgb(60, 60, 60) || b.BackColor == Color.LightGray) {
                            b.BackColor = btnG;
                            b.ForeColor = fg;
                        }
                        if (c.Parent == topBar && b.Text != "X") {
                            b.BackColor = topBar.BackColor;
                            b.ForeColor = fg;
                        }
                    }
                    if (c.HasChildren) themeControls(c.Controls);
                }
            };
            themeControls(Controls);
            
            lblTitle.ForeColor = isDark ? Color.FromArgb(0, 200, 255) : Color.Navy;
            if (lblLicenseStatus.ForeColor != Color.LightGreen) lblLicenseStatus.ForeColor = isDark ? Color.LightGray : Color.DimGray;
            btnTheme.Text = isDark ? "🌙" : "☀️";
            btnInfo.ForeColor = fg;
            btnInfo.BackColor = topBar.BackColor;
        }

        private void ApplyTranslation() {
            btnLang.Text = "🌍 " + currentLang;
            lblAccion.Text = T("Acción:");
            lblDelay.Text = T("Demora (ms):");
            lblReps.Text = T("Reps (0=Inf):");
            lblHotAdd.Text = T("Tecla Agregar:");
            lblHotStart.Text = T("Tecla Iniciar:");
            btnAdd.Text = T("Agregar Acción");
            btnDel.Text = T("Borrar");
            btnDelAll.Text = T("Borrar Todo");
            btnUp.Text = T("Subir");
            btnDown.Text = T("Bajar");
            btnSave.Text = T("Guardar");
            btnLoad.Text = T("Cargar");
            startButton.Text = "▶ " + T("INICIAR");
            stopButton.Text = "⏹ " + T("DETENER");
            btnLicense.Text = "🔑 " + (isPro ? T("PRO Activado") : T("Activar PRO"));
            if (chkHuman != null) chkHuman.Text = T("Movimiento Natural");
            if (chkDriver != null) chkDriver.Text = T("Instalar Drivers");
            
            string modePro = "Modo: PRO", exp = "Expira:", stateLite = "Estado: LITE (5 min o 10 reps max)";
            switch(currentLang) {
                case "EN": modePro = "Mode: PRO"; exp = "Expires:"; stateLite = "Status: LITE (5 min or 10 reps max)"; break;
                case "FR": modePro = "Mode: PRO"; exp = "Expire le:"; stateLite = "Statut: LITE (5 min ou 10 rép max)"; break;
                case "IT": modePro = "Modo: PRO"; exp = "Scade il:"; stateLite = "Stato: LITE (max 5 min o 10 rip)"; break;
                case "DE": modePro = "Modus: PRO"; exp = "Läuft ab:"; stateLite = "Status: LITE (max 5 Min o. 10 Wdh)"; break;
                case "BR": modePro = "Modo: PRO"; exp = "Expira em:"; stateLite = "Status: LITE (máx 5 min ou 10 rep)"; break;
                case "ZH": modePro = "模式: PRO"; exp = "到期:"; stateLite = "状态: LITE (最长5分钟或10次)"; break;
                case "RU": modePro = "Режим: PRO"; exp = "Истекает:"; stateLite = "Статус: LITE (макс. 5 мин или 10 повт)"; break;
            }
            string dateStr = proExpDate.Year > 2099 ? (currentLang == "ES" ? "DE POR VIDA" : "LIFETIME") : proExpDate.ToString("dd/MMM/yyyy", CultureInfo.InvariantCulture).ToUpper();
            lblLicenseStatus.Text = isPro ? $"{modePro} ({exp} {dateStr})" : stateLite;
            
            lblTitle.Text = isPro ? "JM Auto Clicker - PRO Version" : "JM Auto Clicker - LITE Version";

            list.Columns[0].Text = T("Nº");
            list.Columns[1].Text = T("Acción");
            list.Columns[4].Text = T("Demora");
            
            // Context Menu
            var menu = new ContextMenuStrip();
            menu.Items.Add(T("Modificar Demora Seleccionadas")).Click += MenuEditDelay;
            list.ContextMenuStrip = menu;

            // Recargar combo manteniendo id interno (baseActions) para el Save/Load y logica interna
            int idx = cmbAccion.SelectedIndex;
            cmbAccion.Items.Clear();
            foreach(var a in baseActions) cmbAccion.Items.Add(T(a));
            if(idx >= 0 && idx < cmbAccion.Items.Count) cmbAccion.SelectedIndex = idx;
            else if (cmbAccion.Items.Count > 0) cmbAccion.SelectedIndex = 0;
            
            // Traducir lista visualmente
            foreach (ListViewItem it in list.Items) {
                if (it.Tag != null) it.SubItems[1].Text = T(it.Tag.ToString());
            }
        }

        private Button NewFlatBtn(string t, int x, int y, EventHandler evt, Color bg)
        {
            Button b = new Button { Text = t, Location = new Point(x,y), Size = new Size(150, 35), FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0;
            b.Click += evt;
            return b;
        }

        // --- MANAGE ACTIONS ---
        private void AddAction()
        {
            var p = Cursor.Position;
            string actBase = baseActions[cmbAccion.SelectedIndex >= 0 ? cmbAccion.SelectedIndex : 0];

            if (actBase == "Color Guard") {
                ShowColorGuardDialog(null);
                return;
            }

            var item = new ListViewItem((list.Items.Count + 1).ToString());
            item.Tag = actBase;
            item.SubItems.Add(T(actBase));
            item.SubItems.Add(p.X.ToString());
            item.SubItems.Add(p.Y.ToString());
            item.SubItems.Add(numDelay.Value.ToString());
            list.Items.Add(item);
            SaveActions();
        }

        private void ShowColorGuardDialog(ListViewItem editItem = null)
        {
            var dlg = new Form {
                Text = "🎨 Color Guard — Detección de Color",
                Size = new Size(480, 400),
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false,
                BackColor = Color.FromArgb(35, 35, 35), ForeColor = Color.White,
                Font = new Font("Segoe UI", 9)
            };

            // Parse existing config if editing
            string existTag = editItem?.Tag?.ToString() ?? "";
            string[] ep = existTag.StartsWith("ColorGuard|") ? existTag.Split('|') : null;
            Color initColor = ep != null ? Color.FromArgb(int.Parse(ep[1].Split(',')[0]), int.Parse(ep[1].Split(',')[1]), int.Parse(ep[1].Split(',')[2])) : Color.Red;
            int[] erect = ep != null ? ep[2].Split(',').Select(int.Parse).ToArray() : new [] {0,0,200,200};
            string initAction = ep?[3] ?? "ClickLeft";
            int initTol = ep != null ? int.Parse(ep[4]) : 30;
            int initTimeout = ep != null ? int.Parse(ep[5]) : 5000;

            Color pickedColor = initColor;
            int[] region = erect;

            // Color preview swatch
            var colorSwatch = new PictureBox { Location = new Point(20, 20), Size = new Size(40, 40), BackColor = pickedColor, BorderStyle = BorderStyle.Fixed3D };
            var lblColor = new Label { Location = new Point(70, 30), AutoSize = true, Text = $"Color: R={pickedColor.R} G={pickedColor.G} B={pickedColor.B}", ForeColor = Color.LightGray };
            
            var btnPickColor = new Button { Text = "🔬 Capturar color del píxel", Location = new Point(20, 72), Size = new Size(200, 30), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0,122,204), ForeColor = Color.White };
            btnPickColor.FlatAppearance.BorderSize = 0;
            btnPickColor.Click += (s2, e2) => {
                // Small floating panel — user moves mouse freely, live preview
                var picker = new Form {
                    FormBorderStyle = FormBorderStyle.FixedToolWindow,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(20, 20),
                    Size = new Size(320, 125),
                    TopMost = true,
                    Text = "Eyedropper — Cuentagotas",
                    BackColor = Color.FromArgb(30, 30, 30), ForeColor = Color.White,
                    Font = new Font("Segoe UI", 9),
                    KeyPreview = true
                };
                var instLbl = new Label { Text = "Mueve el mouse sobre el color deseado.\nEl preview se actualiza en tiempo real.", Location = new Point(10, 8), AutoSize = true, ForeColor = Color.LightGray };
                var preview2 = new PictureBox { Location = new Point(10, 58), Size = new Size(40, 40), BorderStyle = BorderStyle.Fixed3D };
                var previewLbl = new Label { Location = new Point(60, 68), AutoSize = true, Text = "R=? G=? B=?", ForeColor = Color.LightYellow };
                var btnCapture = new Button { Text = "✅ Capturar", Location = new Point(200, 58), Size = new Size(100, 40), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0,180,100), ForeColor = Color.White, DialogResult = DialogResult.OK };
                btnCapture.FlatAppearance.BorderSize = 0;
                picker.AcceptButton = btnCapture;

                Color liveColor = pickedColor;
                var tmr = new System.Windows.Forms.Timer { Interval = 80, Enabled = true };
                tmr.Tick += (st, et) => {
                    var pt = Cursor.Position;
                    if (new Rectangle(picker.Location, picker.Size).Contains(pt)) return;
                    try {
                        using (Bitmap b2 = new Bitmap(1, 1))
                        using (Graphics g2 = Graphics.FromImage(b2)) {
                            g2.CopyFromScreen(pt, Point.Empty, new Size(1, 1));
                            liveColor = b2.GetPixel(0, 0);
                        }
                        if (!picker.IsDisposed) { preview2.BackColor = liveColor; previewLbl.Text = $"R={liveColor.R} G={liveColor.G} B={liveColor.B}"; }
                    } catch { }
                };

                picker.KeyDown += (sk, ek) => { if (ek.KeyCode == Keys.Escape) { tmr.Stop(); picker.Close(); } };
                foreach (Control c in new Control[] { instLbl, preview2, previewLbl, btnCapture }) picker.Controls.Add(c);

                picker.ShowDialog(); // MODAL — blocks and holds focus properly
                tmr.Stop(); tmr.Dispose();
                if (picker.DialogResult == DialogResult.OK) {
                    pickedColor = liveColor;
                    colorSwatch.BackColor = pickedColor;
                    lblColor.Text = $"Color: R={pickedColor.R} G={pickedColor.G} B={pickedColor.B}";
                }

                dlg.Activate(); // restore focus to color guard dialog
            };

            var btnChooseColor = new Button { Text = "🎨 Paleta", Location = new Point(230, 72), Size = new Size(90, 30), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(60,60,60), ForeColor = Color.White };
            btnChooseColor.FlatAppearance.BorderSize = 0;
            btnChooseColor.Click += (s2, e2) => {
                using (var cd = new ColorDialog()) { if (cd.ShowDialog() == DialogResult.OK) { pickedColor = cd.Color; colorSwatch.BackColor = pickedColor; lblColor.Text = $"Color: R={pickedColor.R} G={pickedColor.G} B={pickedColor.B}"; } }
            };

            // Tolerance
            var lblTol = new Label { Location = new Point(20, 120), AutoSize = true, Text = "Tolerancia (0-100):", ForeColor = Color.LightGray };
            var sliderTol = new TrackBar { Location = new Point(20, 140), Width = 300, Minimum = 0, Maximum = 100, Value = initTol, TickFrequency = 10, BackColor = Color.FromArgb(35,35,35) };
            var lblTolVal = new Label { Location = new Point(330, 148), AutoSize = true, Text = initTol.ToString(), ForeColor = Color.LightGreen };
            sliderTol.ValueChanged += (s2, e2) => lblTolVal.Text = sliderTol.Value.ToString();

            // Area
            var lblArea = new Label { Location = new Point(20, 190), AutoSize = true, Text = $"Área: ({region[0]},{region[1]}) → ({region[2]},{region[3]})", ForeColor = Color.LightGray };
            var btnSelArea = new Button { Text = "🖱️ Seleccionar Área en Pantalla", Location = new Point(20, 210), Size = new Size(220, 30), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(80,0,180), ForeColor = Color.White };
            btnSelArea.FlatAppearance.BorderSize = 0;
            btnSelArea.Click += (s2, e2) => {
                dlg.Hide();
                using (var overlay = new AreaSelectorForm()) {
                    if (overlay.ShowDialog() == DialogResult.OK) {
                        region = new[] { overlay.SelectedRect.Left, overlay.SelectedRect.Top, overlay.SelectedRect.Right, overlay.SelectedRect.Bottom };
                        lblArea.Text = $"Área: ({region[0]},{region[1]}) → ({region[2]},{region[3]})";
                    }
                }
                dlg.Show();
            };

            // Action
            var lblAct = new Label { Location = new Point(20, 255), AutoSize = true, Text = "Acción al detectar:", ForeColor = Color.LightGray };
            var cmbAct = new ComboBox { Location = new Point(20, 275), Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(50,50,50), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            cmbAct.Items.AddRange(new[] { "ClickLeft — Click Izquierdo", "ClickRight — Click Derecho", "Move — Solo mover mouse" });
            cmbAct.SelectedIndex = initAction == "ClickRight" ? 1 : initAction == "Move" ? 2 : 0;

            // Timeout
            var lblTime = new Label { Location = new Point(240, 255), AutoSize = true, Text = "Timeout (ms):", ForeColor = Color.LightGray };
            var numTime = new NumericUpDown { Location = new Point(240, 275), Width = 100, Minimum = 500, Maximum = 60000, Value = initTimeout, BackColor = Color.FromArgb(50,50,50), ForeColor = Color.White };

            // OK / Cancel
            var btnOk = new Button { Text = "✅ Agregar", Location = new Point(20, 320), Size = new Size(130, 35), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0,180,100), ForeColor = Color.White, DialogResult = DialogResult.OK };
            btnOk.FlatAppearance.BorderSize = 0;
            var btnCancel = new Button { Text = "Cancelar", Location = new Point(165, 320), Size = new Size(100, 35), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(80,80,80), ForeColor = Color.White, DialogResult = DialogResult.Cancel };
            btnCancel.FlatAppearance.BorderSize = 0;

            bool confirmed = false;
            btnOk.Click += (s2, e2) => { confirmed = true; dlg.Close(); };
            btnCancel.Click += (s2, e2) => { confirmed = false; dlg.Close(); };
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;

            foreach (Control c in new Control[] { colorSwatch, lblColor, btnPickColor, btnChooseColor, lblTol, sliderTol, lblTolVal, lblArea, btnSelArea, lblAct, cmbAct, lblTime, numTime, btnOk, btnCancel })
                dlg.Controls.Add(c);

            dlg.ShowDialog();
            if (confirmed) {
                string actionStr = cmbAct.SelectedIndex == 1 ? "ClickRight" : cmbAct.SelectedIndex == 2 ? "Move" : "ClickLeft";
                string tag = $"ColorGuard|{pickedColor.R},{pickedColor.G},{pickedColor.B}|{region[0]},{region[1]},{region[2]},{region[3]}|{actionStr}|{sliderTol.Value}|{(int)numTime.Value}";
                
                ListViewItem lvi = editItem ?? new ListViewItem((list.Items.Count + 1).ToString());
                lvi.Tag = tag;
                if (lvi.SubItems.Count < 5) {
                    lvi.SubItems.Add($"🎨 Color Guard ({pickedColor.R},{pickedColor.G},{pickedColor.B})");
                    lvi.SubItems.Add("-"); lvi.SubItems.Add("-"); lvi.SubItems.Add(numDelay.Value.ToString());
                } else {
                    lvi.SubItems[1].Text = $"🎨 Color Guard ({pickedColor.R},{pickedColor.G},{pickedColor.B})";
                }
                if (editItem == null) list.Items.Add(lvi);
                SaveActions();
            }
        }

        private void DeleteSelected() { if(list.SelectedItems.Count>0) { foreach (ListViewItem it in list.SelectedItems) list.Items.Remove(it); Renumber(); SaveActions(); } }
        private void MoveSelected(int dir) { 
            if(list.SelectedItems.Count==0) return; 
            int idx = list.SelectedItems[0].Index, n = idx+dir; 
            if(n<0||n>=list.Items.Count) return;
            var item = list.SelectedItems[0]; list.Items.RemoveAt(idx); list.Items.Insert(n, item); Renumber(); SaveActions();
        }
        private void Renumber() { for (int i = 0; i < list.Items.Count; i++) list.Items[i].Text = (i + 1).ToString(); }
        
        private void MenuEditDelay(object sender, EventArgs e) {
            if (list.SelectedItems.Count == 0) return;
            string v = ShowInputDialog(T("Ingresa la nueva demora en ms (ej: 1000):"), T("Modificar Demora Seleccionadas"));
            if (int.TryParse(v, out int d)) {
                foreach (ListViewItem it in list.SelectedItems) it.SubItems[4].Text = d.ToString();
                SaveActions();
            }
        }

        private void List_KeyDown(object sender, KeyEventArgs e) {
            if (e.Control && e.KeyCode == Keys.C) {
                clipboard.Clear();
                foreach (ListViewItem it in list.SelectedItems)
                    clipboard.Add(new Dictionary<string, string> { {"Act", it.Tag.ToString()}, {"X", it.SubItems[2].Text}, {"Y", it.SubItems[3].Text}, {"D", it.SubItems[4].Text} });
            } else if (e.Control && e.KeyCode == Keys.V) {
                foreach(var a in clipboard) {
                    var it = new ListViewItem((list.Items.Count + 1).ToString());
                    it.Tag = a["Act"];
                    it.SubItems.Add(T(a["Act"])); it.SubItems.Add(a["X"]); it.SubItems.Add(a["Y"]); it.SubItems.Add(a["D"]);
                    list.Items.Add(it);
                }
                SaveActions();
            } else if (e.KeyCode == Keys.Delete) {
                DeleteSelected();
            }
        }

        // --- SAVE/LOAD ---
        private void SaveActions()
        {
            var l = new List<Dictionary<string, string>>();
            foreach (ListViewItem it in list.Items)
                l.Add(new Dictionary<string, string> { {"Act", it.Tag?.ToString() ?? "Click izquierdo"}, {"X", it.SubItems[2].Text}, {"Y", it.SubItems[3].Text}, {"D", it.SubItems[4].Text} });
            File.WriteAllText(configPath, new JavaScriptSerializer().Serialize(l));
        }
        private void LoadActions()
        {
            if (!File.Exists(configPath)) return;
            var l = new JavaScriptSerializer().Deserialize<List<Dictionary<string, string>>>(File.ReadAllText(configPath));
            if (l == null) return;
            foreach (var a in l) {
                var it = new ListViewItem((list.Items.Count + 1).ToString());
                string actb = a["Act"];
                it.Tag = actb;
                it.SubItems.Add(actb.StartsWith("ColorGuard|") ? $"🎨 {actb.Split('|')[1]}" : T(actb));
                it.SubItems.Add(a["X"]); it.SubItems.Add(a["Y"]); it.SubItems.Add(a["D"]);
                list.Items.Add(it);
            }
        }

        private void SaveSettings() {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                File.WriteAllText(settingsPath, $"human={chkHuman.Checked}\ndriver={chkDriver.Checked}\nghost={chkGhostMode.Checked}");
            } catch { }
        }
        private void LoadSettings() {
            try {
                if (!File.Exists(settingsPath)) return;
                foreach (var line in File.ReadAllLines(settingsPath)) {
                    var parts = line.Split('=');
                    if (parts.Length != 2) continue;
                    if (parts[0] == "human" && bool.TryParse(parts[1], out bool h)) chkHuman.Checked = h;
                    if (parts[0] == "ghost" && bool.TryParse(parts[1], out bool g)) chkGhostMode.Checked = g;
                    if (parts[0] == "driver" && bool.TryParse(parts[1], out bool d) && d) {
                        _suppressDriverCheck = true;
                        chkDriver.Checked = true;
                        _suppressDriverCheck = false;
                    }
                }
            } catch { }
        }


        private void SaveScriptToFile() {
            using (var sfd = new SaveFileDialog { Filter = "JMClick Scripts (*.json)|*.json" }) {
                if (sfd.ShowDialog() == DialogResult.OK) {
                    var l = new List<Dictionary<string, string>>();
                    foreach (ListViewItem it in list.Items)
                        l.Add(new Dictionary<string, string> { {"Act", it.Tag?.ToString() ?? "Click izquierdo"}, {"X", it.SubItems[2].Text}, {"Y", it.SubItems[3].Text}, {"D", it.SubItems[4].Text} });
                    File.WriteAllText(sfd.FileName, new JavaScriptSerializer().Serialize(l));
                }
            }
        }
        private void LoadScriptFromFile() {
            using (var ofd = new OpenFileDialog { Filter = "JMClick Scripts (*.json)|*.json" }) {
                if (ofd.ShowDialog() == DialogResult.OK) {
                    var l = new JavaScriptSerializer().Deserialize<List<Dictionary<string, string>>>(File.ReadAllText(ofd.FileName));
                    list.Items.Clear();
                    foreach (var a in l) {
                        var it = new ListViewItem((list.Items.Count + 1).ToString());
                        string actb = a["Act"];
                        it.Tag = actb;
                        it.SubItems.Add(T(actb)); it.SubItems.Add(a["X"]); it.SubItems.Add(a["Y"]); it.SubItems.Add(a["D"]);
                        list.Items.Add(it);
                    }
                    SaveActions();
                }
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            RegisterHotkeys();
        }

        private void RegisterHotkeys()
        {
            UnregisterHotkeys();
            bool r1 = RegisterHotKey(Handle, HOTKEY_ID_ADD, 0, (uint)keyAdd);
            bool r2 = RegisterHotKey(Handle, HOTKEY_ID_START, 0, (uint)keyStart);
            if (!r1 || !r2) {
                MessageBox.Show("¡Alerta! No se pudieron registrar las teclas rápidas (F5/F6).\n\nEs probable que otra aplicación (o una instancia anterior del bot) las esté usando. Por favor, reinicia tu PC para liberar las teclas.", "Error de Hotkeys", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        private void UnregisterHotkeys() { UnregisterHotKey(Handle, HOTKEY_ID_ADD); UnregisterHotKey(Handle, HOTKEY_ID_START); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312) {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_ID_ADD) AddAction();
                if (id == HOTKEY_ID_START) { if (running) StopActions(); else StartActions(); }
            }
            base.WndProc(ref m);
        }

        // --- LITE & PRO ENGINE ---
        private void StartActions()
        {
            if (running || list.Items.Count == 0) return;
            running = true;
            cts = new CancellationTokenSource();
            var token = cts.Token;
            int maxReps = (int)numReps.Value;
            Stopwatch sw = Stopwatch.StartNew();

            Task.Run(() =>
            {
                bool useGhostBg = false;
                Invoke((MethodInvoker)delegate { useGhostBg = chkGhostMode.Checked; });
                if (useGhostBg) Invoke((MethodInvoker)delegate { ghostOverlay.ActivateOverlay(); });

                try {
                    int r = 0;
                    while (running && !token.IsCancellationRequested)
                    {
                        if (maxReps > 0 && r >= maxReps) break;

                        if (!isPro && (sw.ElapsedMilliseconds > 300000 || r >= 10)) { 
                            Invoke((MethodInvoker)delegate { MessageBox.Show("Límite de la versión LITE (5 min o 10 repeticiones) alcanzado. Reinicie o active PRO.", "Info LITE", MessageBoxButtons.OK, MessageBoxIcon.Information); });
                            break;
                        }

                        for (int i=0; i<list.Items.Count; i++)
                        {
                            if (!running || token.IsCancellationRequested) break;
                            ListViewItem it = null;
                            Invoke((MethodInvoker)delegate { 
                                it = list.Items[i];
                                list.SelectedItems.Clear();
                                it.Selected = true;
                                it.EnsureVisible();
                            });
                            
            

                            
                            string actBase = "";
                            Invoke((MethodInvoker)delegate { actBase = it.Tag?.ToString() ?? "Click izquierdo"; });
                            
                            int x = int.TryParse(it.SubItems[2].Text, out var _x) ? _x : Cursor.Position.X;
                            int y = int.TryParse(it.SubItems[3].Text, out var _y) ? _y : Cursor.Position.Y;
                            int delay = int.TryParse(it.SubItems[4].Text, out var _d) ? _d : 1000;

                            bool useHuman = false;
                            bool useDriver = false;
                            bool useGhost = false;
                            Invoke((MethodInvoker)delegate { 
                                useHuman = chkHuman.Checked; 
                                useGhost = chkGhostMode.Checked;
                                useDriver = chkDriver.Checked;
                            });
                            
                            if (useHuman) {
                                int varianza = (int)(delay * 0.15); // +/- 15% random delay
                                delay += rnd.Next(-varianza, varianza + 1);
                            }
                            if (useGhost) {
                                delay = Math.Max(100, delay); // Prevent extreme flicker
                            }

                             if (actBase.Contains("Doble Click")) {
                                bool leftBtn = actBase.Contains("izquierdo");
                                if (useGhost) {
                                    GetCursorPos(out POINT savedPos);
                                    SetCursorPos(x, y);
                                    Thread.Sleep(30);
                                    SendInputMouse(leftBtn, useHuman, useDriver);
                                    Thread.Sleep(rnd.Next(40, 100)); // inter-click delay
                                    SendInputMouse(leftBtn, useHuman, useDriver);
                                    Thread.Sleep(30);
                                    SetCursorPos(savedPos.X, savedPos.Y);
                                    // ghostOverlay.TriggerClick(x, y);
                                } else {
                                    if (useHuman) MoveMouseSmoothly(x, y);
                                    else SetCursorPos(x, y);
                                    SendInputMouse(leftBtn, useHuman, useDriver);
                                    Thread.Sleep(rnd.Next(40, 100)); // inter-click delay
                                    SendInputMouse(leftBtn, useHuman, useDriver);
                                }
                            }
                            else if (actBase == "Scroll arriba") {
                                mouse_event(MOUSEEVENTF_WHEEL, x, y, 120, 0);
                            }
                            else if (actBase == "Scroll abajo") {
                                mouse_event(MOUSEEVENTF_WHEEL, x, y, -120, 0);
                            }
                            else if (actBase.StartsWith("ColorGuard|")) {
                                ExecuteColorGuard(actBase, token);
                            }
                            else if (actBase.Contains("Click")) {
                                bool leftBtn = actBase.Contains("izquierdo");
                                if (useGhost) {
                                    GetCursorPos(out POINT savedPos);
                                    SetCursorPos(x, y);
                                    Thread.Sleep(30);
                                    SendInputMouse(leftBtn, useHuman, useDriver);
                                    Thread.Sleep(30);
                                    SetCursorPos(savedPos.X, savedPos.Y);
                                    // ghostOverlay.TriggerClick(x, y);
                                } else {
                                    if (useHuman) MoveMouseSmoothly(x, y);
                                    else SetCursorPos(x, y);
                                    SendInputMouse(leftBtn, useHuman, useDriver);
                                }
                            }
                            else {
                                SendInputMacro(actBase);
                            }
                            Thread.Sleep(Math.Max(50, delay));
                        }
                        r++;
                    }
                } finally {
                    running = false;
                    Invoke((MethodInvoker)delegate { ghostOverlay.Deact(); });
                }
            });
        }
        private void StopActions() { running = false; cts?.Cancel(); }

        private void ExecuteColorGuard(string tag, CancellationToken token)
        {
            try {
                var parts = tag.Split('|');
                if (parts.Length < 6) return;
                var rgb = parts[1].Split(',');
                int tR = int.Parse(rgb[0]), tG = int.Parse(rgb[1]), tB = int.Parse(rgb[2]);
                var coords = parts[2].Split(',');
                int x1=int.Parse(coords[0]), y1=int.Parse(coords[1]), x2=int.Parse(coords[2]), y2=int.Parse(coords[3]);
                string action = parts[3];
                int tolerance = int.Parse(parts[4]) * 3; // sum of R+G+B diff
                int timeoutMs = int.Parse(parts[5]);

                int rx = Math.Min(x1,x2), ry = Math.Min(y1,y2);
                int w = Math.Abs(x2 - x1), h = Math.Abs(y2 - y1);
                if (w < 1 || h < 1) return;

                var sw2 = Stopwatch.StartNew();
                while (!token.IsCancellationRequested) {
                    if (sw2.ElapsedMilliseconds > timeoutMs) break;

                    // Fast LockBits scan — ~100x faster than GetPixel
                    using (Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
                        using (Graphics g = Graphics.FromImage(bmp))
                            g.CopyFromScreen(rx, ry, 0, 0, new Size(w, h));

                        var bmpData = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        bool found = false;
                        int fx = 0, fy = 0;
                        try {
                            int stride = bmpData.Stride;
                            IntPtr scan0 = bmpData.Scan0;
                            for (int py = 0; py < h && !found; py++) {
                                for (int px = 0; px < w && !found; px++) {
                                    int offset = py * stride + px * 4;
                                    byte b = System.Runtime.InteropServices.Marshal.ReadByte(scan0, offset);
                                    byte gr = System.Runtime.InteropServices.Marshal.ReadByte(scan0, offset + 1);
                                    byte r = System.Runtime.InteropServices.Marshal.ReadByte(scan0, offset + 2);
                                    int diff = Math.Abs(r - tR) + Math.Abs(gr - tG) + Math.Abs(b - tB);
                                    if (diff <= tolerance) {
                                        found = true; fx = rx + px; fy = ry + py;
                                    }
                                }
                            }
                        } finally { bmp.UnlockBits(bmpData); }

                        if (found) {
                            SetCursorPos(fx, fy);
                            Thread.Sleep(30); // let cursor settle
                            if (action == "ClickLeft") SendInputMouse(true, false, false);
                            else if (action == "ClickRight") SendInputMouse(false, false, false);
                            break;
                        }
                    }
                    Thread.Sleep(50);
                }
            } catch { }
        }


        // --- DIRECT INPUT BYPASS (SENDINPUT) ---
        #region Structs Win32
        [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public InputUnion u; }
        [StructLayout(LayoutKind.Explicit)] public struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public HARDWAREINPUT hi; }
        [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] public struct HARDWAREINPUT { public uint uMsg; public ushort wParamL; public ushort wParamH; }
        
        const uint INPUT_MOUSE = 0; const uint INPUT_KEYBOARD = 1;
        const uint MOUSEEVENTF_LEFTDOWN = 0x0002; const uint MOUSEEVENTF_LEFTUP = 0x0004;
        const uint MOUSEEVENTF_RIGHTDOWN = 0x0008; const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        const uint KEYEVENTF_KEYDOWN = 0x0000; const uint KEYEVENTF_KEYUP = 0x0002;
        const uint KEYEVENTF_SCANCODE = 0x0008; 
        #endregion

        // --- PURE GHOST MODE (POSTMESSAGE API) ---
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT Point);
        [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);
        [DllImport("user32.dll")] public static extern IntPtr PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        
        const uint WM_LBUTTONDOWN = 0x0201;
        const uint WM_LBUTTONUP = 0x0202;
        const uint WM_RBUTTONDOWN = 0x0204;
        const uint WM_RBUTTONUP = 0x0205;
        const uint WM_MOUSEMOVE = 0x0200;
        const uint MK_LBUTTON = 0x0001;
        const uint MK_RBUTTON = 0x0002;

        private void SendPostMessageClick(int x, int y, bool isLeft)
        {
            POINT pt = new POINT { X = x, Y = y };
            IntPtr hWnd = WindowFromPoint(pt);
            if (hWnd != IntPtr.Zero)
            {
                POINT clientPt = new POINT { X = x, Y = y };
                ScreenToClient(hWnd, ref clientPt);
                IntPtr lParam = (IntPtr)((clientPt.Y << 16) | (clientPt.X & 0xFFFF));
                
                PostMessage(hWnd, WM_MOUSEMOVE, IntPtr.Zero, lParam);
                Thread.Sleep(10);
                
                uint msgDown = isLeft ? WM_LBUTTONDOWN : WM_RBUTTONDOWN;
                uint msgUp = isLeft ? WM_LBUTTONUP : WM_RBUTTONUP;
                IntPtr wParam = (IntPtr)(isLeft ? MK_LBUTTON : MK_RBUTTON);

                PostMessage(hWnd, msgDown, wParam, lParam);
                Thread.Sleep(rnd.Next(15, 30));
                PostMessage(hWnd, msgUp, IntPtr.Zero, lParam);
            }
        }

        
        // --- GHOST MODE ALTERNATIVO: TOUCH INJECTION ---
        [DllImport("user32.dll")] public static extern bool InitializeTouchInjection(uint maxCount, uint dwMode);
        [DllImport("user32.dll")] public static extern bool InjectTouchInput(uint count, [MarshalAs(UnmanagedType.LPArray)] POINTER_TOUCH_INFO[] contacts);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINTER_TOUCH_INFO {
            public POINTER_INFO pointerInfo;
            public uint touchFlags;
            public uint touchMask;
            public RECT2 rcContact;
            public RECT2 rcOrientation;
            public uint orientation;
            public uint pressure;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINTER_INFO {
            public uint pointerType;
            public uint pointerId;
            public uint frameId;
            public uint pointerFlags;
            public IntPtr sourceDevice;
            public IntPtr hwndTarget;
            public POINT ptPixelLocation;
            public POINT ptHimetricLocation;
            public POINT ptPixelLocationRaw;
            public POINT ptHimetricLocationRaw;
            public uint dwTime;
            public uint historyCount;
            public int InputData;
            public uint dwKeyStates;
            public ulong PerformanceCount;
            public uint ButtonChangeType;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT2 {
            public int left; public int top; public int right; public int bottom;
        }

        private static bool touchInitialized = false;

        private void SendTouchClick(int x, int y)
        {
            if (!touchInitialized) {
                try { touchInitialized = InitializeTouchInjection(1, 0x00000000); } catch { }
            }

            POINTER_TOUCH_INFO contact = new POINTER_TOUCH_INFO();
            contact.pointerInfo.pointerType = 0x00000002;
            contact.pointerInfo.pointerId = 1;
            contact.pointerInfo.ptPixelLocation.X = x;
            contact.pointerInfo.ptPixelLocation.Y = y;
            contact.pointerInfo.pointerFlags = 0x00010000 | 0x00000001 | 0x00000004; 
            contact.touchMask = 0x00000001 | 0x00000004; 
            contact.pressure = 32000;
            contact.rcContact.top = y - 2;
            contact.rcContact.bottom = y + 2;
            contact.rcContact.left = x - 2;
            contact.rcContact.right = x + 2;

            POINTER_TOUCH_INFO[] contacts = new POINTER_TOUCH_INFO[] { contact };
            InjectTouchInput(1, contacts);
            
            Thread.Sleep(rnd.Next(25, 60));

            contacts[0].pointerInfo.pointerFlags = 0x00040000;
            InjectTouchInput(1, contacts);
        }

        private void MoveMouseSmoothly(int destX, int destY)
        {
            Point start = Cursor.Position;
            int dx = destX - start.X;
            int dy = destY - start.Y;

            double steps = Math.Sqrt(dx * dx + dy * dy) / 10.0;
            if (steps < 2) steps = 2; 
            if (steps > 50) steps = 50; 

            int devX = rnd.Next(-70, 70);
            int devY = rnd.Next(-70, 70);
            Point control = new Point(start.X + (dx / 2) + devX, start.Y + (dy / 2) + devY);

            for (double t = 0; t <= 1; t += 1.0 / steps)
            {
                double u = 1 - t;
                double x = (u * u * start.X) + (2 * u * t * control.X) + (t * t * destX);
                double y = (u * u * start.Y) + (2 * u * t * control.Y) + (t * t * destY);
                SetCursorPos((int)x, (int)y);
                Thread.Sleep(rnd.Next(1, 4));
            }

            if (rnd.Next(0, 4) == 0) // 25% chance de Overshoot (Micro-corrección final)
            {
                SetCursorPos(destX + rnd.Next(-4, 5), destY + rnd.Next(-4, 5));
                Thread.Sleep(rnd.Next(15, 25));
            }
            SetCursorPos(destX, destY);
        }

        private void SendInputMouse(bool left, bool isHuman = false, bool isDriver = false)
        {
            if (isDriver && driverManager.IsAvailable) {
                driverManager.SendClick(left, isHuman);
                return;
            }

            INPUT[] inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE; inputs[0].u.mi.dwFlags = left ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_RIGHTDOWN;
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));

            if (isHuman) Thread.Sleep(rnd.Next(15, 45)); // Hold Time Aleatorio

            inputs[0].u.mi.dwFlags = left ? MOUSEEVENTF_LEFTUP : MOUSEEVENTF_RIGHTUP;
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private void SendInputKeyboard(ushort scanCode, bool down)
        {
            bool useDriver = false;
            if (chkDriver != null) Invoke((MethodInvoker)delegate { useDriver = chkDriver.Checked; });
            
            if (useDriver && driverManager.IsAvailable) {
                driverManager.SendKeyStatus(scanCode, down);
                return;
            }

            INPUT[] inputs = new INPUT[1];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].u.ki.wScan = scanCode;
            inputs[0].u.ki.dwFlags = KEYEVENTF_SCANCODE | (down ? KEYEVENTF_KEYDOWN : KEYEVENTF_KEYUP);
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private void SendInputMacro(string act)
        {
            if (act.StartsWith("Ctrl+")) {
                ushort ctrl = (ushort)MapVirtualKey(0x11, 0); // VK_CONTROL
                ushort key = (ushort)MapVirtualKey((uint)char.ToUpper(act[5]), 0);
                SendInputKeyboard(ctrl, true);
                SendInputKeyboard(key, true);
                SendInputKeyboard(key, false);
                SendInputKeyboard(ctrl, false);
                return;
            }

            uint vk = 0;
            switch (act)
            {
                case "Enter": vk = 0x0D; break; case "Tab": vk = 0x09; break; case "Esc": vk = 0x1B; break;
                case "Delete": case "Suprimir": vk = 0x2E; break; case "Retroceso": vk = 0x08; break;
                case "Espacio": vk = 0x20; break; case "Inicio": vk = 0x24; break; case "Fin": vk = 0x23; break;
                case "Re Pág": vk = 0x21; break; case "Av Pág": vk = 0x22; break;
                case "Flecha arriba": vk = 0x26; break; case "Flecha abajo": vk = 0x28; break; 
                case "Flecha izquierda": vk = 0x25; break; case "Flecha derecha": vk = 0x27; break;
                case "F1":vk=0x70;break; case "F2":vk=0x71;break; case "F3":vk=0x72;break; case "F4":vk=0x73;break;
                case "F7":vk=0x76;break; case "F8":vk=0x77;break; case "F9":vk=0x78;break; case "F10":vk=0x79;break;
                case "F11":vk=0x7A;break; case "F12":vk=0x7B;break;
                default:
                    if (act.Length == 1) vk = (uint)(VkKeyScan(act[0]) & 0xFF);
                    break;
            }
            if (vk > 0) {
                ushort sc = (ushort)MapVirtualKey(vk, 0); 
                SendInputKeyboard(sc, true);
                SendInputKeyboard(sc, false);
            }
        }

        // --- HYPER FAST LICENSE SYSTEM ---
        private string GenerateHWID()
        {
            try {
                string cpu = "", baseb = "";
                using (var searcher = new ManagementObjectSearcher("Select ProcessorId From Win32_Processor"))
                    foreach (var m in searcher.Get()) cpu = m["ProcessorId"]?.ToString();
                using (var searcher = new ManagementObjectSearcher("Select SerialNumber From Win32_BaseBoard"))
                    foreach (var m in searcher.Get()) baseb = m["SerialNumber"]?.ToString();
                
                string raw = cpu + baseb;
                using (var md5 = System.Security.Cryptography.MD5.Create()) {
                    return BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(raw))).Replace("-", "").Substring(0, 16);
                }
            } catch { return "HWID-ERROR-" + Environment.MachineName; }
        }

        private void CheckLicenseLocalQuick()
        {
            isPro = false;
            
            if (File.Exists(licensePath)) {
                try {
                    string[] parts = Encoding.UTF8.GetString(Convert.FromBase64String(File.ReadAllText(licensePath))).Split('|');
                    if (parts.Length >= 4 && parts[0] == hwid) {
                        currentSerial = parts[1];
                        DateTime lastChecked = DateTime.Parse(parts[2]);
                        DateTime expires = DateTime.Parse(parts[3]);
                        
                        if ((DateTime.Now - lastChecked).TotalDays <= 30 && DateTime.Now < expires) {
                            UpdateUI_ProStatus(expires);
                        }
                    }
                } catch { }
            }
            ApplyTranslation();
        }

        private static bool _licenseChecking = false;
        private const string WhopApiKey = "apik_BsP3S2q8sGIyC_C4696142_C_73dfc4bb4a05570f93a6ea1f2d05362e838b4c90327271035d3a429ab976bd";

        private async Task CheckLicenseOnlineBG()
        {
            if (_licenseChecking || string.IsNullOrEmpty(currentSerial)) return;
            _licenseChecking = true;
            try {
                using (var client = new HttpClient()) {
                    client.Timeout = TimeSpan.FromSeconds(15);
                    client.DefaultRequestHeaders.Authorization =
                        new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", WhopApiKey);

                    // Step 1: Validate license
                    // We send the current HWID in metadata. 
                    // If it matches exactly (1 device), Whop returns 200.
                    // If it DOESN'T match (different device), Whop returns 400 but might still give us the membership JSON.
                    string body = $"{{\"metadata\": {{\"hwid\": \"{hwid}\"}}}}";
                    var validateResp = await client.PostAsync(
                        $"https://api.whop.com/api/v2/memberships/{Uri.EscapeDataString(currentSerial.Trim())}/validate_license",
                        new StringContent(body, Encoding.UTF8, "application/json"));

                    string json = await validateResp.Content.ReadAsStringAsync();
                    int sc = (int)validateResp.StatusCode;

                    if (sc != 200 && sc != 201 && sc != 400) {
                        Invoke((MethodInvoker)delegate {
                            isPro = false; ApplyTranslation();
                            MessageBox.Show($"Serial inválido o expirado (Error {sc}).\nVerificá tu licencia en whop.com.",
                                "Licencia Inválida", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                        return;
                    }

                    // Parse membership ID and status
                    string membershipId = "";
                    var idMatch = Regex.Match(json, "\"id\"\\s*:\\s*\"([^\"]+)\"");
                    if (idMatch.Success) membershipId = idMatch.Groups[1].Value;

                    var statusMatch = Regex.Match(json, "\"status\"\\s*:\\s*\"([^\"]+)\"");
                    if (statusMatch.Success && statusMatch.Groups[1].Value != "active" && 
                        statusMatch.Groups[1].Value != "trialing" && statusMatch.Groups[1].Value != "completed") {
                         // Not an active license
                         Invoke((MethodInvoker)delegate {
                            isPro = false; ApplyTranslation();
                            MessageBox.Show("Tu suscripción no está activa.\nEstado: " + statusMatch.Groups[1].Value,
                                "Licencia Inactiva", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                        return;
                    }

                    // Parse expiry date
                    DateTime expDate = DateTime.MaxValue;
                    
                    try {
                        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
                        var root = js.Deserialize<Dictionary<string, object>>(json);
                        
                        // Check metadata.expires_at
                        if (root.TryGetValue("metadata", out object metaObj) && metaObj is Dictionary<string, object> metaDict) {
                            if (metaDict.TryGetValue("expires_at", out object expObj) && expObj != null) {
                                string dateStr = expObj.ToString();
                                string[] formats = { "yyyy-MM-ddTHH:mm:ssZ", "yyyy-MM-ddTHH:mm:ss.fffZ", "yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy" };
                                if (DateTime.TryParse(dateStr, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime d1)) {
                                    expDate = d1.ToLocalTime();
                                } else if (DateTime.TryParseExact(dateStr, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime d2)) {
                                    expDate = d2.ToLocalTime();
                                } else if (DateTime.TryParse(dateStr, out DateTime d3)) {
                                    expDate = d3.ToLocalTime();
                                }
                            }
                        }
                        
                        // Fallback checking valid_until / renewal_period_end
                        if (expDate == DateTime.MaxValue) {
                            if (root.TryGetValue("valid_until", out object vuObj) && vuObj != null) {
                                if (long.TryParse(vuObj.ToString(), out long vuTs)) expDate = DateTimeOffset.FromUnixTimeSeconds(vuTs).LocalDateTime;
                            } else if (root.TryGetValue("renewal_period_end", out object rpeObj) && rpeObj != null) {
                                if (long.TryParse(rpeObj.ToString(), out long rpeTs)) expDate = DateTimeOffset.FromUnixTimeSeconds(rpeTs).LocalDateTime;
                            }
                        }
                    } catch {
                        // Regex fallback
                        var metaExpMatch = Regex.Match(json, "\"expires_at\"\\s*:\\s*\"([^\"]+)\"");
                        if (metaExpMatch.Success && DateTime.TryParse(metaExpMatch.Groups[1].Value, out DateTime metaDate)) {
                            expDate = metaDate.ToLocalTime();
                        } else {
                            var expMatch = Regex.Match(json, "\"(?:valid_until|renewal_period_end)\"\\s*:\\s*(\\d+)");
                            if (expMatch.Success && long.TryParse(expMatch.Groups[1].Value, out long unixTs))
                                expDate = DateTimeOffset.FromUnixTimeSeconds(unixTs).LocalDateTime;
                        }
                    }

                    // Step 2: Read hwids array from metadata (our 5-device system)
                    var hwids = new List<string>();
                    var hwidsMatch = Regex.Match(json, "\"hwids\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    if (hwidsMatch.Success) {
                        string hwidsRaw = hwidsMatch.Groups[1].Value.Replace("\\\"", "\"");
                        var hwidMatches = Regex.Matches(hwidsRaw, "\"([^\"]+)\"");
                        foreach (Match m in hwidMatches) hwids.Add(m.Groups[1].Value);
                    }

                    // Step 3: Handle our 5-device logic
                    if (!hwids.Contains(hwid)) {
                        if (hwids.Count >= 5) {
                            Invoke((MethodInvoker)delegate {
                                isPro = false; ApplyTranslation();
                                MessageBox.Show(
                                    "Límite de 5 dispositivos alcanzado.\n" +
                                    "Desvinculá un PC desde tu panel en:\nwhop.com/joined/jm-auto-clicker/",
                                    "Dispositivos Agotados", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            });
                            return;
                        }

                        // Register this HWID
                        hwids.Add(hwid);
                        string hwidsArr = "[" + string.Join(",", hwids.ConvertAll(h => "\"" + h + "\"")) + "]";
                        string hwidsEsc = hwidsArr.Replace("\"", "\\\"");
                        string patchBody = "{\"metadata\":{\"hwids\":\"" + hwidsEsc + "\"}}";

                        if (!string.IsNullOrEmpty(membershipId)) {
                            var patchReq = new HttpRequestMessage(new HttpMethod("PATCH"),
                                $"https://api.whop.com/api/v5/memberships/{membershipId}") {
                                Content = new StringContent(patchBody, Encoding.UTF8, "application/json")
                            };
                            await client.SendAsync(patchReq);
                        }
                    }

                    // Success! Save local cache (30-day offline grace period)
                    string cachePayload = $"{hwid}|{currentSerial}|{DateTime.Now:O}|{expDate:O}";
                    File.WriteAllText(licensePath, Convert.ToBase64String(Encoding.UTF8.GetBytes(cachePayload)));

                    Invoke((MethodInvoker)delegate { UpdateUI_ProStatus(expDate); });
                }
            } catch { /* Network error — keep local cache */ }
            finally { _licenseChecking = false; }
        }


        private void UpdateUI_ProStatus(DateTime exp)
        {
            isPro = true;
            proExpDate = exp;
            ApplyTranslation(); 
        }

        public static string ShowInputDialog(string text, string caption)
        {
            Form prompt = new Form() { Width = 400, Height = 220, FormBorderStyle = FormBorderStyle.FixedDialog,Text = caption, StartPosition = FormStartPosition.CenterScreen, BackColor=Color.FromArgb(40,40,40), ForeColor=Color.White };
            Label textLabel = new Label() { Left = 20, Top=20, Width=340, Text=text, AutoSize=true, Font = new Font("Segoe UI", 9) };
            TextBox textBox = new TextBox() { Left = 20, Top=80, Width=340, BackColor=Color.FromArgb(60,60,60), ForeColor=Color.White, Font = new Font("Segoe UI", 11) };
            Button confirmation = new Button() { Text = "OK", Left=260, Width=100, Top=120, DialogResult = DialogResult.OK, FlatStyle=FlatStyle.Flat, BackColor=Color.FromArgb(0,180,100) };
            confirmation.FlatAppearance.BorderSize = 0;
            confirmation.Click += (sender, e) => { prompt.Close(); };
            prompt.Controls.Add(textBox); prompt.Controls.Add(confirmation); prompt.Controls.Add(textLabel);
            prompt.AcceptButton = confirmation;
            return prompt.ShowDialog() == DialogResult.OK ? textBox.Text : "";
        }

        private void ShowLicenseDialog()
        {
            if (isPro && !string.IsNullOrEmpty(currentSerial)) {
                // Copyable serial dialog
                var dlgSerial = new Form {
                    Text = T("PRO Activado"), Size = new Size(420, 220),
                    StartPosition = FormStartPosition.CenterScreen,
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    MaximizeBox = false, BackColor = Color.FromArgb(35,35,35), ForeColor = Color.White,
                    Font = new Font("Segoe UI", 9)
                };
                string dateStrDialog = proExpDate.Year > 2099 ? (currentLang == "ES" ? "DE POR VIDA" : "LIFETIME") : proExpDate.ToString("dd/MMM/yyyy", System.Globalization.CultureInfo.InvariantCulture).ToUpper();
                var lblSInfo = new Label { Text = $"{T("Tu licencia PRO está activa.")}\n{T("Expira: ")} {dateStrDialog}", Location = new Point(15,15), AutoSize = true, ForeColor = Color.LightGreen };
                var lblSLbl = new Label { Text = "SERIAL (Ctrl+C para copiar):", Location = new Point(15, 60), AutoSize = true, ForeColor = Color.LightGray };
                var txtSerial = new TextBox { Text = currentSerial, Location = new Point(15, 80), Width = 370, ReadOnly = true, BackColor = Color.FromArgb(50,50,50), ForeColor = Color.LightYellow, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 10) };
                txtSerial.Click += (s2, e2) => txtSerial.SelectAll();
                var lblHwidLbl = new Label { Text = $"HWID: {hwid}", Location = new Point(15, 115), AutoSize = true, ForeColor = Color.Gray };
                var btnClose = new Button { Text = "Cerrar", Location = new Point(180, 145), Size = new Size(100, 30), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0,180,100), ForeColor = Color.White, DialogResult = DialogResult.OK };
                btnClose.FlatAppearance.BorderSize = 0;
                foreach (Control c in new Control[] { lblSInfo, lblSLbl, txtSerial, lblHwidLbl, btnClose }) dlgSerial.Controls.Add(c);
                dlgSerial.ShowDialog();
                return;
            }
            // Custom activation dialog with Whop link
            var dlgAct = new Form { Text = T("Activar PRO"), Size = new Size(440, 280), StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, BackColor = Color.FromArgb(35,35,35), ForeColor = Color.White, Font = new Font("Segoe UI", 9) };
            var lblHwidAct = new Label { Text = T("Tu ID de Hardware es:\n") + hwid, Location = new Point(15,15), AutoSize = true, ForeColor = Color.LightGray };
            var lblBuyLbl = new Label { Text = "🛒 " + (currentLang == "EN" ? "Get your license at:" : currentLang == "FR" ? "Achetez votre licence:" : currentLang == "DE" ? "Lizenz kaufen unter:" : currentLang == "BR" ? "Compre sua licença em:" : "Comprá tu licencia en:"), Location = new Point(15, 80), AutoSize = true, ForeColor = Color.LightGreen };
            var lnkBuy = new LinkLabel { Text = "whop.com/joined/jm-auto-clicker", Location = new Point(15, 100), AutoSize = true, LinkColor = Color.FromArgb(0,200,255) };
            lnkBuy.Click += (s2,e2) => { try { Process.Start(new ProcessStartInfo("https://whop.com/joined/jm-auto-clicker/") { UseShellExecute = true }); } catch {} };
            var lblSerialLbl = new Label { Text = T("Ingresa tu SERIAL:"), Location = new Point(15, 135), AutoSize = true };
            var txtSerialAct = new TextBox { Location = new Point(15, 155), Width = 390, BackColor = Color.FromArgb(60,60,60), ForeColor = Color.LightYellow, Font = new Font("Consolas", 10) };
            var btnActOk = new Button { Text = "OK", Location = new Point(310, 200), Size = new Size(95, 30), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0,180,100), ForeColor = Color.White, DialogResult = DialogResult.OK };
            btnActOk.FlatAppearance.BorderSize = 0;
            dlgAct.AcceptButton = btnActOk;
            foreach (Control c in new Control[] { lblHwidAct, lblBuyLbl, lnkBuy, lblSerialLbl, txtSerialAct, btnActOk }) dlgAct.Controls.Add(c);

            if (dlgAct.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(txtSerialAct.Text)) {
                currentSerial = txtSerialAct.Text.Trim();
                Task.Run(async () => { await CheckLicenseOnlineBG(); });
            }
        }
    }

    // --- AREA SELECTOR OVERLAY (for Color Guard) ---
    public class AreaSelectorForm : Form
    {
        public Rectangle SelectedRect { get; private set; }
        private Point _start;
        private Rectangle _rect;
        private bool _dragging;

        public AreaSelectorForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            TopMost = true;
            Opacity = 0.35;
            BackColor = Color.Black;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _start = e.Location; _dragging = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_dragging) return;
            int x = Math.Min(_start.X, e.X), y = Math.Min(_start.Y, e.Y);
            _rect = new Rectangle(x, y, Math.Abs(e.X - _start.X), Math.Abs(e.Y - _start.Y));
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            _dragging = false;
            SelectedRect = new Rectangle(
                PointToScreen(new Point(_rect.X, _rect.Y)).X,
                PointToScreen(new Point(_rect.X, _rect.Y)).Y,
                _rect.Width, _rect.Height);
            DialogResult = DialogResult.OK;
            Close();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_rect.Width > 0 && _rect.Height > 0) {
                e.Graphics.FillRectangle(new SolidBrush(Color.FromArgb(80, 0, 180, 255)), _rect);
                e.Graphics.DrawRectangle(new Pen(Color.Cyan, 2), _rect);
                e.Graphics.DrawString($"{_rect.Width} x {_rect.Height}", new Font("Segoe UI",10), Brushes.White, _rect.X + 4, _rect.Y + 4);
            }
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } }
    }

    // --- GHOST OVERLAY ---
    public class GhostOverlay : Form
    {
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int WS_EX_TOOLWINDOW = 0x80;

        private Point _clickPosition = Point.Empty;
        private float _rippleRadius = 0f;
        private float _rippleOpacity = 1f;
        private bool _showRipple = false;
        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly object _lock = new object();

        private const float MAX_RIPPLE_RADIUS = 30f;
        private const float RIPPLE_GROW_SPEED = 3f;
        private const float RIPPLE_FADE_SPEED = 0.08f;
        private const int INDICATOR_SIZE = 12;

        public GhostOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
            DoubleBuffered = true;

            var bounds = SystemInformation.VirtualScreen;
            Location = new Point(bounds.Left, bounds.Top);
            Size = new Size(bounds.Width, bounds.Height);

            _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _animTimer.Tick += AnimTimer_Tick;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            IntPtr hwnd = Handle;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW);
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW; return cp; }
        }

        public void ActivateOverlay() { if (!Visible) Show(); }
        public void Deact()
        {
            _animTimer.Stop();
            lock (_lock) { _clickPosition = Point.Empty; _showRipple = false; }
            if (Visible) Hide();
        }

        public void TriggerClick(int screenX, int screenY)
        {
            lock (_lock)
            {
                _clickPosition = new Point(screenX - Left, screenY - Top);
                _rippleRadius = 0f;
                _rippleOpacity = 1f;
                _showRipple = true;
            }
            if (InvokeRequired) { try { BeginInvoke(new Action(() => { if (!_animTimer.Enabled) _animTimer.Start(); })); } catch { } }
            else { if (!_animTimer.Enabled) _animTimer.Start(); }
        }

        private void AnimTimer_Tick(object sender, EventArgs e)
        {
            lock (_lock)
            {
                if (!_showRipple) { _animTimer.Stop(); return; }
                _rippleRadius += RIPPLE_GROW_SPEED;
                _rippleOpacity -= RIPPLE_FADE_SPEED;
                if (_rippleOpacity <= 0 || _rippleRadius >= MAX_RIPPLE_RADIUS) _rippleOpacity = 0;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            lock (_lock)
            {
                if (_clickPosition == Point.Empty) return;
                int cx = _clickPosition.X, cy = _clickPosition.Y;
                using (var glowBrush = new SolidBrush(Color.FromArgb(80, 255, 50, 50)))
                    g.FillEllipse(glowBrush, cx - (INDICATOR_SIZE+8)/2, cy - (INDICATOR_SIZE+8)/2, INDICATOR_SIZE+8, INDICATOR_SIZE+8);
                using (var coreBrush = new SolidBrush(Color.FromArgb(230, 255, 30, 30)))
                    g.FillEllipse(coreBrush, cx - INDICATOR_SIZE/2, cy - INDICATOR_SIZE/2, INDICATOR_SIZE, INDICATOR_SIZE);
                using (var highlight = new SolidBrush(Color.FromArgb(180, 255, 255, 255)))
                    g.FillEllipse(highlight, cx - 2, cy - 2 - 1, 4, 4);
                if (_showRipple && _rippleOpacity > 0)
                {
                    int alpha = Math.Max(0, Math.Min(255, (int)(255 * _rippleOpacity)));
                    using (var ripplePen = new Pen(Color.FromArgb(alpha, 255, 60, 60), 2f))
                    {
                        float r = _rippleRadius;
                        g.DrawEllipse(ripplePen, cx - r, cy - r, r * 2, r * 2);
                    }
                }
                using (var crossPen = new Pen(Color.FromArgb(120, 255, 80, 80), 1f))
                {
                    int crossLen = 18;
                    g.DrawLine(crossPen, cx - crossLen, cy, cx - INDICATOR_SIZE / 2 - 2, cy);
                    g.DrawLine(crossPen, cx + INDICATOR_SIZE / 2 + 2, cy, cx + crossLen, cy);
                    g.DrawLine(crossPen, cx, cy - crossLen, cx, cy - INDICATOR_SIZE / 2 - 2);
                    g.DrawLine(crossPen, cx, cy + INDICATOR_SIZE / 2 + 2, cx, cy + crossLen);
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _animTimer.Stop(); _animTimer.Dispose();
            base.OnFormClosing(e);
        }
    }
}
