using System;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace PlanetCNC
{
    internal static class Core
    {
        private static byte[] Key()
        {
            return Hex("BEB1EF37FFCCC66512B140C780E51D4F648EB72C30C9E38770DBE161A04ABA75");
        }
        private static byte[] Iv()
        {
            return Hex("12B140C780E51D4F604D925A48DC0DE0");
        }
        private static byte[] Hex(string h)
        {
            byte[] b = new byte[h.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(h.Substring(i * 2, 2), 16);
            return b;
        }

        private static readonly string[] Blacklist = { "MUFKWOQJOGTKUOQY", "MUFSYXVCIGHGUKER" };

        private static byte[] Crypt(byte[] data, byte[] key, byte[] iv, bool enc)
        {
            using (MemoryStream ms = new MemoryStream())
            using (Rijndael r = Rijndael.Create())
            {
                r.Key = key; r.IV = iv;
                ICryptoTransform t = enc ? r.CreateEncryptor() : r.CreateDecryptor();
                using (CryptoStream cs = new CryptoStream(ms, t, CryptoStreamMode.Write))
                {
                    cs.Write(data, 0, data.Length);
                    cs.Close();
                    return ms.ToArray();
                }
            }
        }

        public static char ChecksumChar(string prefixNoLast)
        {
            byte b = 0;
            foreach (byte x in Encoding.GetEncoding(1250).GetBytes(prefixNoLast.Replace("-", ""))) b ^= x;
            return (char)(b % 25 + 65);
        }

        public static bool IsValidSerial(string s)
        {
            byte[] d = Encoding.GetEncoding(1250).GetBytes(s.Replace("-", ""));
            if (d.Length == 0) return false;
            byte b = 0;
            for (int i = 0; i < d.Length - 1; i++) b ^= d[i];
            return d[d.Length - 1] == (b % 25 + 65);
        }

        public static string Build(string serial, DateTime dt)
        {
            string sn = serial.Replace("-", "");
            if (sn.Length != 16)
                throw new ArgumentException("SW or HW ID must be 16 characters (without dashes), now " + sn.Length + ".");
            if (!IsValidSerial(sn))
                throw new ArgumentException("SW or HW ID is not valid.");
            if (Array.IndexOf(Blacklist, sn) >= 0)
                throw new ArgumentException("SW or HW ID is blacklisted.");

            byte[] plain;
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(Encoding.GetEncoding(1250).GetBytes(sn));
                bw.Write(Guid.NewGuid().ToByteArray());
                bw.Write(Guid.NewGuid().ToByteArray());
                bw.Write((byte)0);
                bw.Write(dt.ToBinary());
                plain = ms.ToArray();
            }
            return Convert.ToBase64String(Crypt(plain, Key(), Iv(), true), Base64FormattingOptions.None);
        }
    }

    internal sealed class MainForm : Form
    {
        private TextBox txtSerial, txtOutput;
        private Label lblChecksum;
        private CheckBox chkFull;

        public MainForm()
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            using (var stream = asm.GetManifestResourceStream("PlanetCNC.favicon.ico"))
            {
                this.Icon = new Icon(stream);
            }

            Text = "PlanetCNC Token Generator";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(440, 250);
            Font = new Font("Tahoma", 9f);

            int x = 16;
            int w = ClientSize.Width - 2 * x;

            Label l1 = new Label();
            l1.Text = "SW/HW ID:";
            l1.SetBounds(x, 16, w, 18);
            Controls.Add(l1);

            txtSerial = new TextBox();
            txtSerial.SetBounds(x, 36, w, 26);
            txtSerial.Font = new Font("Consolas", 11f);
            txtSerial.Text = "";
            txtSerial.TextChanged += delegate { UpdateChecksum(); };
            Controls.Add(txtSerial);

            lblChecksum = new Label();
            lblChecksum.SetBounds(x, 66, w, 18);
            Controls.Add(lblChecksum);

            chkFull = new CheckBox();
            chkFull.Checked = true;

            Button btnGen = new Button();
            btnGen.Text = "Get Token";
            btnGen.SetBounds(x, 122, 180, 32);
            btnGen.Click += delegate { OnGenerate(); };
            Controls.Add(btnGen);

            Button btnCopy = new Button();
            btnCopy.Text = "Copy Token";
            btnCopy.SetBounds(x + 190, 122, 120, 32);
            btnCopy.Click += delegate
            {
                if (txtOutput.TextLength > 0) Clipboard.SetText(txtOutput.Text);
            };
            Controls.Add(btnCopy);

            Label l2 = new Label();
            l2.Text = "Token:";
            l2.SetBounds(x, 164, w, 18);
            Controls.Add(l2);

            txtOutput = new TextBox();
            txtOutput.SetBounds(x, 184, w, 50);
            txtOutput.Multiline = true;
            txtOutput.ReadOnly = true;
            txtOutput.ScrollBars = ScrollBars.Vertical;
            txtOutput.BackColor = Color.FromArgb(245, 245, 245);
            txtOutput.Font = new Font("Consolas", 9f);
            Controls.Add(txtOutput);

            UpdateChecksum();
            AcceptButton = btnGen;
        }

        private void UpdateChecksum()
        {
            string sn = txtSerial.Text.Replace("-", "");
            if (sn.Length == 16)
            {
                if (Core.IsValidSerial(sn))
                {
                    lblChecksum.Text = "checksum OK";
                    lblChecksum.ForeColor = Color.Green;
                }
                else
                {
                    lblChecksum.Text = "checksum FAIL - Last character must be: '" +
                                       Core.ChecksumChar(sn.Substring(0, 15)) + "'";
                    lblChecksum.ForeColor = Color.Firebrick;
                }
            }
            else
            {
                lblChecksum.Text = sn.Length + "/16 characters";
                lblChecksum.ForeColor = Color.Gray;
            }
        }

        private void OnGenerate()
        {
            try
            {
                DateTime dt = chkFull.Checked
                    ? new DateTime(3000, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                    : DateTime.Now;
                txtOutput.Text = Core.Build(txtSerial.Text.Trim(), dt);
            }
            catch (Exception ex)
            {
                txtOutput.Text = "";
                MessageBox.Show(ex.Message, "Error",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
