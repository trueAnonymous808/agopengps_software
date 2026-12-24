using System;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Windows.Forms;
using System.Windows.Threading;
using AgLibrary.Logging;

namespace AgIO
{
    public partial class FormSerialMonitor : Form
    {
        //class variables
        private readonly FormLoop mf = null;

        public static string portName = "***";
        public static int baudRate = 115200;

        public SerialPort sp = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One);
        private readonly Dispatcher _dispatcher;

        private bool logOn = false;

        public FormSerialMonitor(Form callingForm)
        {
            //get copy of the calling main form
            mf = callingForm as FormLoop;
            _dispatcher = Dispatcher.CurrentDispatcher;
            InitializeComponent();
        }

        private void FormUDp_Load(object sender, EventArgs e)
        {
            cboxPort.Items.Clear();
            foreach (string s in System.IO.Ports.SerialPort.GetPortNames())
            {
                cboxPort.Items.Add(s);
            }
        }

        #region IMUSerialPort //--------------------------------------------------------------------

        private void ReceivePort(string sentence)
        {
            textBoxRcv.AppendText(sentence);
        }

        //open the Arduino serial port
        public void OpenPort()
        {
            try
            {
                if (sp.IsOpen) return;
                sp.PortName = portName;   // (none chosen yet: it throws)
                sp.BaudRate = baudRate;
                sp.DataReceived -= sp_DataReceived;   // (once, also after a try that failed)
                sp.DataReceived += sp_DataReceived;
                sp.DtrEnable = true;
                sp.RtsEnable = true;
                sp.Open();
            }
            catch (Exception ex)
            {
                Log.EventWriter("Catch - > Open Arduino Serial" + ex.ToString());
            }

            if (sp.IsOpen)
            {
                //short delay for the use of mega2560, it is working in debugmode with breakpoint
                System.Threading.Thread.Sleep(500); // 500 was not enough

                sp.DiscardOutBuffer();
                sp.DiscardInBuffer();
            }
        }

        //close the machine port
        public void ClosePort()
        {
            if (sp.IsOpen)
            {
                sp.DataReceived -= sp_DataReceived;
                try
                {
                    sp.Close();
                }
                catch (Exception e)
                {
                    Log.EventWriter("Catch -> Closing Machine Serial Port" + e.ToString());
                    AgLibrary.Localization.UiTranslator.Show(e.Message, "Connection already terminated??");
                }

                sp.Dispose();
            }
        }

        private void sp_DataReceived(object sender, System.IO.Ports.SerialDataReceivedEventArgs e)
        {
            if (sp.IsOpen)
            {
                try
                {
                    string sentence = sp.ReadExisting();
                    _dispatcher.BeginInvoke(DispatcherPriority.Background, (MethodInvoker)(() => ReceivePort(sentence)));
                }
                catch (Exception)
                {

                }
            }
        }

        #endregion IMUSerialPort //--------------------------------------------------------------------

        private void btnSerialCancel_Click(object sender, EventArgs e)
        {
            mf.isLogMonitorOn = false;
            Close();
        }

        private void btnHelp_Click(object sender, EventArgs e)
        {
            //System.Diagnostics.Process.Start(gStr.gsSerialMonHelp);
        }

        private void cboxPort_SelectedIndexChanged(object sender, EventArgs e)
        {
            sp.PortName = cboxPort.Text;
            portName = cboxPort.Text;
        }

        private void cboxBaud_SelectedIndexChanged(object sender, EventArgs e)
        {
            sp.BaudRate = Convert.ToInt32(cboxBaud.Text);
            baudRate = Convert.ToInt32(cboxBaud.Text);
        }

        private void btnOpenSerial_Click(object sender, EventArgs e)
        {
            OpenPort();
            if (sp.IsOpen)
            {
                cboxBaud.Enabled = false;
                cboxPort.Enabled = false;
                btnCloseSerial.Enabled = true;
                btnOpenSerial.Enabled = false;
                lblCurrentBaud.Text = sp.BaudRate.ToString();
                lblCurrentPort.Text = sp.PortName;
            }
            else
            {
                cboxBaud.Enabled = true;
                cboxPort.Enabled = true;
                btnCloseSerial.Enabled = false;
                btnOpenSerial.Enabled = true;
                AgLibrary.Localization.UiTranslator.Show("Unable to connect to Port");
            }
        }

        private void btnRescan_Click(object sender, EventArgs e)
        {
            cboxPort.Items.Clear();

            foreach (string s in System.IO.Ports.SerialPort.GetPortNames())
            {
                cboxPort.Items.Add(s);
            }
        }

        private void btnCloseSerial_Click(object sender, EventArgs e)
        {
            ClosePort();
            if (sp.IsOpen)
            {
                cboxBaud.Enabled = false;
                cboxPort.Enabled = false;
                btnCloseSerial.Enabled = true;
                btnOpenSerial.Enabled = false;
            }
            else
            {
                cboxBaud.Enabled = true;
                cboxPort.Enabled = true;
                btnCloseSerial.Enabled = false;
                btnOpenSerial.Enabled = true;
            }
        }

        private void btnLog_Click(object sender, EventArgs e)
        {
            logOn = !logOn;
            if (logOn)
            {
                btnLog.BackColor = Color.LightGreen;
                mf.isLogMonitorOn = true;
                timer1.Enabled = true;
            }
            else
            {
                btnLog.BackColor = Color.Transparent;
                mf.isLogMonitorOn = false;
                timer1.Enabled = false;
            }
        }

        private void timer1_Tick(object sender, EventArgs e)
        {
            textBoxRcv.AppendText(mf.logMonitorSentence.ToString());
            mf.logMonitorSentence.Clear();
        }

        private void btnFileSave_Click(object sender, EventArgs e)
        {
            // with the other logs: the program's own folder is often not writable
            string path = Path.Combine(RegistrySettings.logsDirectory, "zAgIO_SerialMon_log.txt");
            try
            {
                File.WriteAllText(path, textBoxRcv.Text);
            }
            catch (Exception ex)
            {
                mf.TimedMessageBox(3000, "Could not save", ex.Message);
                return;
            }

            mf.TimedMessageBox(2000, "File Saved", path);
        }

        private void FormSerialMonitor_FormClosing(object sender, FormClosingEventArgs e)
        {
            ClosePort();   // left open, nothing else could use the port until AgIO is closed
            mf.isLogMonitorOn = false;
        }

        private void btnClear_Click(object sender, EventArgs e)
        {
            textBoxRcv.Text = "";
        }
    }
}