using System;
using System.IO.Ports;

namespace GPS_Out
{
    public class SerialSend
    {
        private readonly frmStart mf;
        private volatile bool cWriteTimeOut = false;
        private volatile bool cPortLost = false;
        private bool cWanted;   // the port is to be open: opened by the user or by the automatic connection
        private SerialPort Sport;
        private System.Windows.Forms.Timer Timer1 = new System.Windows.Forms.Timer();
        private int WriteErrorCount;

        public SerialSend(frmStart CalledFrom)
        {
            this.mf = CalledFrom;
            Sport = NewPort(Properties.Settings.Default.Port, Properties.Settings.Default.Baud);
            Timer1.Interval = 1000;
            Timer1.Tick += new EventHandler(CheckConnection);

            if (Properties.Settings.Default.AutoConnect && Properties.Settings.Default.SerialSuccessful)
            {
                // the adapter may not be there yet right after switching on: it is tried again every second
                Open();
                cWanted = true;
                Properties.Settings.Default.SerialSuccessful = true;
                Timer1.Start();
            }
        }

        private static SerialPort NewPort(string name, int baud)
        {
            return new SerialPort(name, baud)
            {
                WriteTimeout = 500,
                Parity = Parity.None,
                DataBits = 8,
                StopBits = StopBits.One
            };
        }

        public int Baud
        {
            get { return Sport.BaudRate; }
            set
            {
                if (!Sport.IsOpen && value > 0 && value < 115201)
                {
                    Sport.BaudRate = value;
                    Properties.Settings.Default.Baud = Sport.BaudRate;
                }
            }
        }

        public string PortNm
        {
            get { return Sport.PortName; }
            set
            {
                if (!Sport.IsOpen && value != "")
                {
                    Sport.PortName = value;
                    Properties.Settings.Default.Port = Sport.PortName;
                }
            }
        }

        public void Close()
        {
            cWanted = false;
            try
            {
                Timer1.Stop();
                if (Sport.IsOpen)
                {
                    Sport.Close();
                    Sport.Dispose();
                }
            }
            catch (Exception ex)
            {
                mf.Tls.WriteErrorLog("SerialSend/CloseRCport: " + ex.Message);
            }
        }

        public bool IsOpen()
        {
            return Sport.IsOpen;
        }

        public bool Open()
        {
            bool Result = false;
            try
            {
                if (SerialPortExists(Sport.PortName))
                {
                    if (!Sport.IsOpen) Sport.Open();

                    if (Sport.IsOpen)
                    {
                        Sport.DiscardOutBuffer();
                        WriteErrorCount = 0;
                        cWriteTimeOut = false;
                        cPortLost = false;
                        cWanted = true;
                        Timer1.Start();
                        Result = true;
                    }
                }
            }
            catch (Exception ex)
            {
                mf.Tls.WriteErrorLog("SerialSend/OpenRCport: " + ex.Message);
            }
            Properties.Settings.Default.SerialSuccessful = Result;
            return Result;
        }

        public void SendStringData(String data)
        {
            SerialPort port = Sport;   // (the timer may put a new one in its place)
            if (port.IsOpen && !cPortLost)
            {
                try
                {
                    port.Write(data + "\r\n");
                    cWriteTimeOut = false;
                }
                catch (Exception ex)
                {
                    if (ex is TimeoutException) cWriteTimeOut = true;
                    else cPortLost = true;   // pulled out
                    mf.Tls.WriteErrorLog("SerialSend/SendStringData: " + ex.Message);
                }
            }
        }

        private void CheckConnection(object myObject, EventArgs myEventArgs)
        {
            if (cWanted && (cPortLost || !Sport.IsOpen))
            {
                // the adapter was pulled out, or was not there yet: opened again when it is back
                if (!SerialPortExists(Sport.PortName)) return;
                SerialPort old = Sport;
                Sport = NewPort(old.PortName, old.BaudRate);
                try { old.Dispose(); } catch (Exception) { }
                bool again = Open();
                cWanted = true;
                Properties.Settings.Default.SerialSuccessful = true;
                if (again) mf.SetPortButtons1();
                return;
            }

            if (cWriteTimeOut)
            {
                if (++WriteErrorCount > 2)
                {
                    mf.Tls.ShowHelp(Sport.PortName + " is not sending correctly. It will be closed.", "Serial Port", 5000, true, false, true);
                    Close();
                    mf.SetPortButtons1();
                }
            }
            else
            {
                WriteErrorCount = 0;
            }
        }

        private bool SerialPortExists(string Name)
        {
            bool Result = false;
            foreach (string s in SerialPort.GetPortNames())
            {
                if (s == Name)
                {
                    Result = true;
                    break;
                }
            }
            return Result;
        }
    }
}