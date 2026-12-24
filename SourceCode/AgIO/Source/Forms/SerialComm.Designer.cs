//Please, if you use this, share the improvements

using System.IO.Ports;
using System;
using System.Windows.Forms;
using System.Linq;
using System.Globalization;
using AgLibrary.Logging;

namespace AgIO
{
    public partial class FormLoop
    {
        //B5,62,7F,PGN_ID,Length
        private int totalHeaderByteCount = 5;

        public static string portNameGPS = "***";
        public static int baudRateGPS = 4800;

        public static string portNameGPS2 = "***";
        public static int baudRateGPS2 = 4800;

        public static string portNameRtcm = "***";
        public static int baudRateRtcm = 4800;

        public static string portNameIMU = "***";
        public static int baudRateIMU = 38400;

        public static string portNameSteerModule = "***";
        public static int baudRateSteerModule = 38400;

        public static string portNameMachineModule = "***";
        public static int baudRateMachineModule = 38400;

        //used to decide to autoconnect section arduino this run
        public string recvGPSSentence = "GPS";
        public string recvGPS2Sentence = "GPS2";
        public string recvIMUSentence = "IMU";
        public string recvSteerModuleSentence = "Module 1";
        public string recvMachineModuleSentence = "Module 2";

        public bool isGPSCommOpen = false;

        public byte checksumSent = 0;
        public byte checksumRecd = 0;

        //used to decide to autoconnect autosteer arduino this run
        public bool wasGPSConnectedLastRun = false;
        public bool wasMachineModuleConnectedLastRun = false;
        public bool wasSteerModuleConnectedLastRun = false;
        public bool wasIMUConnectedLastRun = false;
        public bool wasRtcmConnectedLastRun = false;

        // the ports the user wants open (connected by hand, or open at the last run). A port that drops (USB hiccup, a
        // device slow to show up at boot) stays wanted and is opened again by ReconnectSerialPorts; only the user's
        // own disconnect clears it
        public bool wantGPSPort, wantIMUPort, wantSteerPort, wantMachinePort, wantRtcmPort;

        //serial port gps is connected to
        public SerialPort spGPS = new SerialPort(portNameGPS, baudRateGPS, Parity.None, 8, StopBits.One);

        //serial port gps2 is connected to
        public SerialPort spGPS2 = new SerialPort(portNameGPS2, baudRateGPS2, Parity.None, 8, StopBits.One);

        //serial port gps is connected to
        public SerialPort spRtcm = new SerialPort(portNameRtcm, baudRateRtcm, Parity.None, 8, StopBits.One);

        //serial port Arduino is connected to
        public SerialPort spIMU = new SerialPort(portNameIMU, baudRateIMU, Parity.None, 8, StopBits.One);

        //serial port Arduino is connected to
        public SerialPort spSteerModule = new SerialPort(portNameSteerModule, baudRateSteerModule, Parity.None, 8, StopBits.One);

        //serial port Arduino is connected to
        public SerialPort spMachineModule = new SerialPort(portNameMachineModule, baudRateMachineModule, Parity.None, 8, StopBits.One);

        //lists for parsing incoming bytes
        private byte[] pgnSteerModule = new byte[22];
        private byte[] pgnMachineModule = new byte[22];
        private byte[] pgnIMU = new byte[22];

        #region IMUSerialPort //--------------------------------------------------------------------
        private void ReceiveIMUPort(byte[] Data)
        {
            SendToLoopBackMessageAOG(Data);
            traffic.helloFromIMU = 0;
        }

        //Send machine info out to machine board
        public void SendIMUPort(byte[] items, int numItems)
        {
            //Tell Arduino to turn section on or off accordingly
            if (spIMU.IsOpen)
            {
                try
                {
                    spIMU.Write(items, 0, numItems);
                }
                catch (Exception)
                {
                    CloseIMUPort(false);
                }
            }
        }

        //open the Arduino serial port
        public void OpenIMUPort(bool quiet = false)
        {
            if (!spIMU.IsOpen)
            {
                spIMU.PortName = portNameIMU;
                spIMU.BaudRate = baudRateIMU;
                spIMU.DataReceived -= sp_DataReceivedIMU;
                spIMU.DataReceived += sp_DataReceivedIMU;
                spIMU.DtrEnable = true;
                spIMU.RtsEnable = true;
                spIMU.WriteTimeout = 500;   // a stalled device: the write fails (and the port is reopened) instead of hanging AgIO
            }

            try { spIMU.Open(); }
            catch (Exception ex)
            {
                Log.EventWriter("No Arduino Port, IMU Port Exc: " + ex.ToString());

                if (!quiet)
                    AgLibrary.Localization.UiTranslator.Show(ex.Message + "\n\r" + "\n\r" + "Go to Settings -> COM Ports to Fix", "No Arduino Port Active");


                // (the port stays wanted: a device slow to show up at boot is opened when it comes)
                wasIMUConnectedLastRun = false;
            }

            if (spIMU.IsOpen)
            {
                //short delay for the use of mega2560, it is working in debugmode with breakpoint
                System.Threading.Thread.Sleep(500); // 500 was not enough

                spIMU.DiscardOutBuffer();
                spIMU.DiscardInBuffer();

                Properties.Settings.Default.setPort_portNameIMU = portNameIMU;
                Properties.Settings.Default.setPort_wasIMUConnected = true;
                Properties.Settings.Default.Save();
                wasIMUConnectedLastRun = true;
                wantIMUPort = true;
                lblIMUComm.Text = portNameIMU;
            }
        }

        //close the machine port
        public void CloseIMUPort(bool byUser = true)
        {
            if (byUser) wantIMUPort = false;
            if (spIMU.IsOpen)
            {
                spIMU.DataReceived -= sp_DataReceivedIMU;
                try
                {
                    spIMU.Close();
                    byte[] imuClose = new byte[] { 0x80, 0x81, 0x7C, 0xD4, 2, 1, 0, 0xCC };

                    //tell AOG IMU is disconnected
                    SendToLoopBackMessageAOG(imuClose);
                }

                catch (Exception e)
                {
                    Log.EventWriter("Closing Machine Serial Port" + e.ToString());
                    if (byUser) AgLibrary.Localization.UiTranslator.Show(e.Message, "Connection already terminated??");
                }

                if (byUser)
                {
                    Properties.Settings.Default.setPort_wasIMUConnected = false;
                    Properties.Settings.Default.Save();
                }

                spIMU.Dispose();
                wasIMUConnectedLastRun = false;
            }

            else
            {
                byte[] imuClose = new byte[] { 0x80, 0x81, 0x7C, 0xD4, 2, 1, 0, 0xCC };

                //tell AOG IMU is disconnected
                SendToLoopBackMessageAOG(imuClose);
                wasIMUConnectedLastRun = false;
            }

            wasIMUConnectedLastRun = false;
            lblIMUComm.Text = "---";
        }

        private void sp_DataReceivedIMU(object sender, System.IO.Ports.SerialDataReceivedEventArgs e)
        {
            if (spIMU.IsOpen)
            {
                byte[] ByteList;
                ByteList = pgnIMU;

                try
                {
                    if (spIMU.BytesToRead > 100)
                    {
                        spIMU.DiscardInBuffer();
                        return;
                    }

                    byte a;

                    int aas = spIMU.BytesToRead;

                    for (int i = 0; i < aas; i++)
                    {
                        a = (byte)spIMU.ReadByte();

                        switch (ByteList[21])
                        {
                            case 0: //find 0x80
                                {
                                    if (a == 128) ByteList[ByteList[21]++] = a;
                                    else ByteList[21] = 0;
                                    break;
                                }

                            case 1:  //find 0x81   
                                {
                                    if (a == 129) ByteList[ByteList[21]++] = a;
                                    else
                                    {
                                        if (a == 181)
                                        {
                                            ByteList[21] = 0;
                                            ByteList[ByteList[21]++] = a;
                                        }
                                        else ByteList[21] = 0;
                                    }
                                    break;
                                }

                            case 2: //Source Address (7F)
                                {
                                    if (a < 128 && a > 120)
                                        ByteList[ByteList[21]++] = a;
                                    else ByteList[21] = 0;
                                    break;
                                }

                            case 3: //PGN ID
                                {
                                    ByteList[ByteList[21]++] = a;
                                    break;
                                }

                            case 4: //Num of data bytes
                                {
                                    ByteList[ByteList[21]++] = a;
                                    break;
                                }

                            default: //Data load and Checksum
                                {
                                    if (ByteList[21] > 4)
                                    {
                                        int length = ByteList[4] + totalHeaderByteCount;
                                        if ((ByteList[21]) < length)
                                        {
                                            ByteList[ByteList[21]++] = a;
                                            break;
                                        }
                                        else
                                        {
                                            //crc
                                            int CK_A = 0;
                                            for (int j = 2; j < length; j++)
                                            {
                                                CK_A = CK_A + ByteList[j];
                                            }

                                            //if checksum matches finish and update main thread
                                            if (a == (byte)(CK_A))
                                            {
                                                length++;
                                                ByteList[ByteList[21]++] = (byte)CK_A;
                                                // copied here: the buffer takes the next frame before the UI thread gets to it
                                                byte[] frame = new byte[length];
                                                Array.Copy(ByteList, frame, length);
                                                BeginInvoke((MethodInvoker)(() => ReceiveIMUPort(frame)));
                                            }

                                            //clear out the current pgn
                                            ByteList[21] = 0;
                                            return;
                                        }
                                    }

                                    break;
                                }
                        }
                    }
                }
                catch
                {
                    ByteList[21] = 0;
                }
            }
        }
        #endregion ----------------------------------------------------------------

        #region SteerModuleSerialPort //--------------------------------------------------------------------
        private void ReceiveSteerModulePort(byte[] Data)
        {
            SendToLoopBackMessageAOG(Data);
            traffic.helloFromAutoSteer = 0;
        }

        //Send machine info out to machine board
        public void SendSteerModulePort(byte[] items, int numItems)
        {
            //Tell Arduino to turn section on or off accordingly
            if (spSteerModule.IsOpen)
            {
                try
                {
                    spSteerModule.Write(items, 0, numItems);
                }
                catch (Exception ex)
                {
                    Log.EventWriter("Catch - > Serial Steer module disconnect: " + ex.ToString());
                    CloseSteerModulePort(false);
                }
            }
        }

        //open the Arduino serial port
        public void OpenSteerModulePort(bool quiet = false)
        {
            if (!spSteerModule.IsOpen)
            {
                spSteerModule.PortName = portNameSteerModule;
                spSteerModule.BaudRate = baudRateSteerModule;
                spSteerModule.DataReceived -= sp_DataReceivedSteerModule;
                spSteerModule.DataReceived += sp_DataReceivedSteerModule;
                spSteerModule.DtrEnable = true;
                spSteerModule.RtsEnable = true;
                spSteerModule.WriteTimeout = 500;   // a stalled device: the write fails (and the port is reopened) instead of hanging AgIO
            }

            try
            {
                spSteerModule.Open();
                //short delay for the use of mega2560, it is working in debugmode with breakpoint
                System.Threading.Thread.Sleep(1000); // 500 was not enough

            }
            catch (Exception e)
            {
                Log.EventWriter("Opening Machine Port" + e.ToString());

                if (!quiet)
                    AgLibrary.Localization.UiTranslator.Show(e.Message + "\n\r" + "\n\r" + "Go to Settings -> COM Ports to Fix", "No Arduino Port Active");


                // (the port stays wanted: a device slow to show up at boot is opened when it comes)
            }

            if (spSteerModule.IsOpen)
            {
                spSteerModule.DiscardOutBuffer();
                spSteerModule.DiscardInBuffer();

                Properties.Settings.Default.setPort_portNameSteer = portNameSteerModule;
                Properties.Settings.Default.setPort_wasSteerModuleConnected = true;
                Properties.Settings.Default.Save();

                wasSteerModuleConnectedLastRun = true;

                wantSteerPort = true;
                lblMod1Comm.Text = portNameSteerModule;
            }
        }

        //close the machine port
        public void CloseSteerModulePort(bool byUser = true)
        {
            if (byUser) wantSteerPort = false;
            if (spSteerModule.IsOpen)
            {
                spSteerModule.DataReceived -= sp_DataReceivedSteerModule;
                try { spSteerModule.Close(); }
                catch (Exception e)
                {
                    Log.EventWriter("Closing Machine Serial Port" + e.ToString());
                    if (byUser) AgLibrary.Localization.UiTranslator.Show(e.Message, "Connection already terminated??");
                }

                if (byUser)
                {
                    Properties.Settings.Default.setPort_wasSteerModuleConnected = false;
                    Properties.Settings.Default.Save();
                }

                spSteerModule.Dispose();
            }

            wasSteerModuleConnectedLastRun = false;
            lblMod1Comm.Text = "---";
        }

        private void sp_DataReceivedSteerModule(object sender, System.IO.Ports.SerialDataReceivedEventArgs e)
        {
            if (spSteerModule.IsOpen)
            {
                byte[] ByteList;
                ByteList = pgnSteerModule;

                try
                {
                    if (spSteerModule.BytesToRead > 100)
                    {
                        spSteerModule.DiscardInBuffer();
                        return;
                    }

                    byte a;

                    int aas = spSteerModule.BytesToRead;

                    for (int i = 0; i < aas; i++)
                    {
                        a = (byte)spSteerModule.ReadByte();

                        switch (ByteList[21])
                        {
                            case 0: //find 0x80
                                {
                                    if (a == 128) ByteList[ByteList[21]++] = a;
                                    else ByteList[21] = 0;
                                    break;
                                }

                            case 1:  //find 0x81   
                                {
                                    if (a == 129) ByteList[ByteList[21]++] = a;
                                    else
                                    {
                                        if (a == 181)
                                        {
                                            ByteList[21] = 0;
                                            ByteList[ByteList[21]++] = a;
                                        }
                                        else ByteList[21] = 0;
                                    }
                                    break;
                                }

                            case 2: //Source Address (7F)
                                {
                                    if (a < 128 && a > 120)
                                        ByteList[ByteList[21]++] = a;
                                    else ByteList[21] = 0;
                                    break;
                                }

                            case 3: //PGN ID
                                {
                                    ByteList[ByteList[21]++] = a;
                                    break;
                                }

                            case 4: //Num of data bytes
                                {
                                    ByteList[ByteList[21]++] = a;
                                    break;
                                }

                            default: //Data load and Checksum
                                {
                                    if (ByteList[21] > 4)
                                    {
                                        int length = ByteList[4] + totalHeaderByteCount;
                                        if ((ByteList[21]) < length)
                                        {
                                            ByteList[ByteList[21]++] = a;
                                            break;
                                        }
                                        else
                                        {
                                            //crc
                                            int CK_A = 0;
                                            for (int j = 2; j < length; j++)
                                            {
                                                CK_A = CK_A + ByteList[j];
                                            }

                                            //if checksum matches finish and update main thread
                                            if (a == (byte)(CK_A))
                                            {
                                                length++;
                                                ByteList[ByteList[21]++] = (byte)CK_A;
                                                // copied here: the buffer takes the next frame before the UI thread gets to it
                                                byte[] frame = new byte[length];
                                                Array.Copy(ByteList, frame, length);
                                                BeginInvoke((MethodInvoker)(() => ReceiveSteerModulePort(frame)));
                                            }

                                            //clear out the current pgn
                                            ByteList[21] = 0;
                                            return;
                                        }
                                    }

                                    break;
                                }
                        }
                    }
                }
                catch (Exception)
                {
                    ByteList[21] = 0;
                }
            }
        }
        #endregion ----------------------------------------------------------------

        #region MachineModuleSerialPort // Machine Port ------------------------------------------------

        private void ReceiveMachineModulePort(byte[] Data)
        {
            try
            {
                SendToLoopBackMessageAOG(Data);
                traffic.helloFromMachine = 0;
            }
            catch (Exception e)
            {
                Log.EventWriter("Machine Module Send Exc: " + e.ToString());
            }
        }

        //Send machine info out to machine board
        public void SendMachineModulePort(byte[] items, int numItems)
        {
            if (spMachineModule.IsOpen)
            {
                try
                {
                    spMachineModule.Write(items, 0, numItems);
                }
                catch (Exception ex)
                {
                    Log.EventWriter("Catch - > Serial Machine module disconnect: " + ex.ToString());
                    CloseMachineModulePort(false);
                }
            }
        }

        //open the Arduino serial port
        public void OpenMachineModulePort(bool quiet = false)
        {
            if (!spMachineModule.IsOpen)
            {
                spMachineModule.PortName = portNameMachineModule;
                spMachineModule.BaudRate = baudRateMachineModule;
                spMachineModule.DataReceived -= sp_DataReceivedMachineModule;
                spMachineModule.DataReceived += sp_DataReceivedMachineModule;
                spMachineModule.DtrEnable = true;
                spMachineModule.RtsEnable = true;
                spMachineModule.WriteTimeout = 500;   // a stalled device: the write fails (and the port is reopened) instead of hanging AgIO
            }

            try
            {
                spMachineModule.Open();
                //short delay for the use of mega2560, it is working in debugmode with breakpoint
                System.Threading.Thread.Sleep(1000); // 500 was not enough

            }
            catch (Exception e)
            {
                Log.EventWriter("Opening Machine Port: " + e.ToString());

                if (!quiet)
                    AgLibrary.Localization.UiTranslator.Show(e.Message + "\n\r" + "\n\r" + "Go to Settings -> COM Ports to Fix", "No Arduino Port Active");


                // (the port stays wanted: a device slow to show up at boot is opened when it comes)
            }

            if (spMachineModule.IsOpen)
            {
                spMachineModule.DiscardOutBuffer();
                spMachineModule.DiscardInBuffer();

                Properties.Settings.Default.setPort_portNameMachine = portNameMachineModule;
                Properties.Settings.Default.setPort_wasMachineModuleConnected = true;
                Properties.Settings.Default.Save();

                wasMachineModuleConnectedLastRun = true;

                wantMachinePort = true;
                lblMod2Comm.Text = portNameMachineModule;
            }
        }

        //close the machine port
        public void CloseMachineModulePort(bool byUser = true)
        {
            if (byUser) wantMachinePort = false;
            if (spMachineModule.IsOpen)
            {
                spMachineModule.DataReceived -= sp_DataReceivedMachineModule;
                try { spMachineModule.Close(); }
                catch (Exception e)
                {
                    Log.EventWriter("Closing Machine Serial Port: " + e.ToString());
                    if (byUser) AgLibrary.Localization.UiTranslator.Show(e.Message, "Connection already terminated??");
                }

                if (byUser)
                {
                    Properties.Settings.Default.setPort_wasMachineModuleConnected = false;
                    Properties.Settings.Default.Save();
                }

                spMachineModule.Dispose();
            }

            wasMachineModuleConnectedLastRun = false;
            lblMod2Comm.Text = "---";
        }

        private void sp_DataReceivedMachineModule(object sender, System.IO.Ports.SerialDataReceivedEventArgs e)
        {
            if (spMachineModule.IsOpen)
            {
                byte[] ByteList;
                ByteList = pgnMachineModule;

                try
                {
                    if (spMachineModule.BytesToRead > 100)
                    {
                        spMachineModule.DiscardInBuffer();
                        return;
                    }

                    byte a;

                    int aas = spMachineModule.BytesToRead;

                    for (int i = 0; i < aas; i++)
                    {
                        a = (byte)spMachineModule.ReadByte();

                        switch (ByteList[21])
                        {
                            case 0: //find 0x80
                                {
                                    if (a == 128) ByteList[ByteList[21]++] = a;
                                    else ByteList[21] = 0;
                                    break;
                                }

                            case 1:  //find 0x81   
                                {
                                    if (a == 129) ByteList[ByteList[21]++] = a;
                                    else
                                    {
                                        if (a == 181)
                                        {
                                            ByteList[21] = 0;
                                            ByteList[ByteList[21]++] = a;
                                        }
                                        else ByteList[21] = 0;
                                    }
                                    break;
                                }

                            case 2: //Source Address (7F)
                                {
                                    if (a < 128 && a > 120)
                                        ByteList[ByteList[21]++] = a;
                                    else ByteList[21] = 0;
                                    break;
                                }

                            case 3: //PGN ID
                                {
                                    ByteList[ByteList[21]++] = a;
                                    break;
                                }

                            case 4: //Num of data bytes
                                {
                                    ByteList[ByteList[21]++] = a;
                                    break;
                                }

                            default: //Data load and Checksum
                                {
                                    if (ByteList[21] > 4)
                                    {
                                        int length = ByteList[4] + totalHeaderByteCount;
                                        if ((ByteList[21]) < length)
                                        {
                                            ByteList[ByteList[21]++] = a;
                                            break;
                                        }
                                        else
                                        {
                                            //crc
                                            int CK_A = 0;
                                            for (int j = 2; j < length; j++)
                                            {
                                                CK_A = CK_A + ByteList[j];
                                            }

                                            //if checksum matches finish and update main thread
                                            if (a == (byte)(CK_A))
                                            {
                                                ByteList[ByteList[21]++] = (byte)CK_A;
                                                length++;
                                                // copied here: the buffer takes the next frame before the UI thread gets to it
                                                byte[] frame = new byte[length];
                                                Array.Copy(ByteList, frame, length);
                                                BeginInvoke((MethodInvoker)(() => ReceiveMachineModulePort(frame)));
                                            }

                                            //clear out the current pgn
                                            ByteList[21] = 0;
                                            return;
                                        }
                                    }

                                    break;
                                }
                        }
                    }
                }
                catch (Exception)
                {
                    ByteList[21] = 0;
                }
            }
        }
        #endregion --------------------------------------------------------------------

        #region GPS SerialPort --------------------------------------------------------------------------

        // Same target as SendGPSPort, for the NTRIP client's own thread: no logging, because the
        // event log may only be written from the UI thread. Returns false when nothing was written.
        public bool WriteGpsPortQuiet(byte[] data)
        {
            try
            {
                if (spRtcm.IsOpen)
                {
                    spRtcm.Write(data, 0, data.Length);
                    return true;
                }
                else if (spGPS.IsOpen)
                {
                    spGPS.Write(data, 0, data.Length);
                    return true;
                }
            }
            catch (Exception)
            {
                //the port was closed or unplugged meanwhile
            }
            return false;
        }

        public void SendGPSPort(byte[] data)
        {
            try
            {
                if (spRtcm.IsOpen)
                {
                    spRtcm.Write(data, 0, data.Length);
                }

                else if (spGPS.IsOpen)
                {
                    spGPS.Write(data, 0, data.Length);
                }
            }
            catch (Exception e)
            {
                Log.EventWriter("Opening RTCM Port: " + e.ToString());
            }
        }

        public void OpenGPSPort()
        {

            if (spGPS.IsOpen)
            {
                //close it first
                CloseGPSPort(false);
            }


            if (!spGPS.IsOpen)
            {
                spGPS.PortName = portNameGPS;
                spGPS.BaudRate = baudRateGPS;
                spGPS.DataReceived -= sp_DataReceivedGPS;
                spGPS.DataReceived += sp_DataReceivedGPS;
                spGPS.WriteTimeout = 1000;
            }

            try { spGPS.Open(); }
            catch (Exception ex)
            {
                Log.EventWriter("Catch - > Serial GPS Open Fail: " + ex.ToString());
            }

            if (spGPS.IsOpen)
            {
                //discard any stuff in the buffers
                spGPS.DiscardOutBuffer();
                spGPS.DiscardInBuffer();

                Properties.Settings.Default.setPort_portNameGPS = portNameGPS;
                Properties.Settings.Default.setPort_baudRateGPS = baudRateGPS;
                Properties.Settings.Default.setPort_wasGPSConnected = true;
                Properties.Settings.Default.Save();
                lblGPS1Comm.Text = portNameGPS;
                wasGPSConnectedLastRun = true;
                wantGPSPort = true;
            }
        }
        public void CloseGPSPort(bool byUser = true)
        {
            if (byUser) wantGPSPort = false;
            try { spGPS.Close(); }
            catch (Exception e)
            {
                Log.EventWriter("Closing GPS Port" + e.ToString());
                if (byUser) AgLibrary.Localization.UiTranslator.Show(e.Message, "Connection already terminated?");
            }

            spGPS.Dispose();
            lblGPS1Comm.Text = "---";
            wasGPSConnectedLastRun = false;
        }

        //called by the GPS delegate every time a chunk is rec'd
        private void ReceiveGPSPort(string sentence)
        {
            rawBuffer += sentence;
            ParseNMEA(ref rawBuffer);

            traffic.cntrGPSOut += sentence.Length;
            if (isGPSCommOpen) recvGPSSentence = sentence;
        }

        // RTCM 3 frames the receiver sends between its NMEA (raw observations and ephemerides for TDCP in
        // AgOpenGPS): read as bytes, the frames go to AgOpenGPS on their own loopback port, the rest is NMEA text
        // as before. ReadExisting would turn every byte above 127 into '?' and spoil the frames.
        private readonly AgLibrary.Gnss.Rtcm3Frames gpsFrames = new AgLibrary.Gnss.Rtcm3Frames();
        private readonly byte[] gpsReadBuffer = new byte[8192];
        private readonly System.Collections.Generic.List<byte[]> gpsFrameList = new System.Collections.Generic.List<byte[]>();
        private readonly System.Collections.Generic.List<byte> gpsTextList = new System.Collections.Generic.List<byte>();
        private static readonly System.Net.IPEndPoint epRawGnss = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, AgLibrary.Gnss.Rtcm3Frames.LocalPort);

        // The receiver's binary data that comes over UDP (a GPS module passing the serial stream on)
        private readonly AgLibrary.Gnss.Rtcm3Frames udpGpsFrames = new AgLibrary.Gnss.Rtcm3Frames();

        // what goes on as NMEA from that stream: whole printable lines only, never the bytes of a broken frame
        private readonly AgLibrary.Gnss.NmeaLineFilter udpGpsText = new AgLibrary.Gnss.NmeaLineFilter();

        /// <summary>UDP data from the GPS module with binary frames in it: the frames out, the NMEA on as before.</summary>
        private void ReceiveGpsBinaryUdp(byte[] data)
        {
            var frames = new System.Collections.Generic.List<byte[]>();
            var text = new System.Collections.Generic.List<byte>();
            udpGpsFrames.Feed(data, data.Length, frames, text);
            foreach (byte[] frame in frames) SendDataToLoopBack(AgLibrary.Gnss.Rtcm3Frames.Tagged(AgLibrary.Gnss.Rtcm3Frames.TagRover, frame), epRawGnss);
            var replies = new System.Collections.Generic.List<byte[]>();
            udpGpsReplies.Take(frames, text, replies);
            RaiseGnssReplies(replies);
            traffic.cntrGPSOut += data.Length;
            if (text.Count == 0) return;
            string lines = udpGpsText.Take(text);
            if (lines.Length == 0) return;
            rawBuffer += lines;
            ParseNMEA(ref rawBuffer);
        }

        private static bool HasBinaryGnss(byte[] data)
        {
            if (data.Length == 0) return false;
            if (data[0] == AgLibrary.Gnss.Rtcm3Frames.Preamble) return true;
            if (data.Length > 1 && data[0] == AgLibrary.Gnss.Rtcm3Frames.UbxSync1 && data[1] == AgLibrary.Gnss.Rtcm3Frames.UbxSync2) return true;
            if (data[0] != '$') return false;
            for (int i = 1; i < data.Length; i++) if (data[i] > 127) return true;   // NMEA with binary after it
            return false;
        }

        // The correction stream's ephemerides for TDCP: receivers that send raw phase but not the orbits still
        // get them this way (most casters send them). Only the ephemerides go on, never the base's observations.
        private readonly AgLibrary.Gnss.Rtcm3Frames ntripFrames = new AgLibrary.Gnss.Rtcm3Frames();
        private readonly object ntripTapLock = new object();

        /// <summary>Correction bytes as they come (from any NTRIP client or radio thread).</summary>
        public void TapCorrections(byte[] data, int count)
        {
            try
            {
                var frames = new System.Collections.Generic.List<byte[]>();
                lock (ntripTapLock) ntripFrames.Feed(data, count, frames, new System.Collections.Generic.List<byte>());
                foreach (byte[] frame in frames) TapCorrectionFrame(frame);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>One whole correction frame.</summary>
        public void TapCorrectionFrame(byte[] frame)
        {
            try
            {
                if (AgLibrary.Gnss.Rtcm3Frames.IsEphemeris(AgLibrary.Gnss.Rtcm3Frames.RtcmType(frame)) && AgLibrary.Gnss.Rtcm3Frames.CheckCrc(frame))
                    SendDataToLoopBack(AgLibrary.Gnss.Rtcm3Frames.Tagged(AgLibrary.Gnss.Rtcm3Frames.TagCorrections, frame), epRawGnss);
            }
            catch (Exception)
            {
            }
        }

        //serial port receive in its own thread
        private void sp_DataReceivedGPS(object sender, System.IO.Ports.SerialDataReceivedEventArgs e)
        {
            if (spGPS.IsOpen)
            {
                try
                {
                    int count = spGPS.Read(gpsReadBuffer, 0, Math.Min(gpsReadBuffer.Length, Math.Max(1, spGPS.BytesToRead)));
                    gpsFrameList.Clear();
                    gpsTextList.Clear();
                    gpsFrames.Feed(gpsReadBuffer, count, gpsFrameList, gpsTextList);
                    foreach (byte[] frame in gpsFrameList) SendDataToLoopBack(AgLibrary.Gnss.Rtcm3Frames.Tagged(AgLibrary.Gnss.Rtcm3Frames.TagRover, frame), epRawGnss);
                    var replies = new System.Collections.Generic.List<byte[]>();
                    gpsReplies.Take(gpsFrameList, gpsTextList, replies);
                    if (replies.Count > 0) BeginInvoke((MethodInvoker)(() => RaiseGnssReplies(replies)));
                    if (gpsTextList.Count == 0) return;
                    string sentence = System.Text.Encoding.ASCII.GetString(gpsTextList.ToArray());
                    BeginInvoke((MethodInvoker)(() => ReceiveGPSPort(sentence)));
                }
                catch (Exception)
                {
                }
            }
        }
        #endregion SerialPortGPS

        #region GPS2 SerialPort //--------------------------------------------------------------------------

        //called by the GPS2 delegate every time a chunk is rec'd
        private void ReceiveGPS2Port(string sentence)
        {
            recvGPS2Sentence = sentence;
        }
        public void SendGPS2Port(byte[] data)
        {
            try
            {
                if (spGPS2.IsOpen)
                {
                    spGPS2.Write(data, 0, data.Length);
                }
            }
            catch (Exception)
            {
            }

        }
        public void OpenGPS2Port()
        {
            //close it first
            CloseGPS2Port();

            if (!spGPS2.IsOpen)
            {
                spGPS2.PortName = portNameGPS2;
                spGPS2.BaudRate = baudRateGPS2;
                spGPS2.DataReceived -= sp_DataReceivedGPS2;
                spGPS2.DataReceived += sp_DataReceivedGPS2;
                spGPS2.WriteTimeout = 1000;
            }

            try { spGPS2.Open(); }
            catch (Exception ex)
            {
                Log.EventWriter("Catch - > Serial GPS Open Fail: " + ex.ToString());
            }

            if (spGPS2.IsOpen)
            {
                //discard any stuff in the buffers
                spGPS2.DiscardOutBuffer();
                spGPS2.DiscardInBuffer();

                Properties.Settings.Default.setPort_portNameGPS2 = portNameGPS2;
                Properties.Settings.Default.setPort_baudRateGPS2 = baudRateGPS2;
                Properties.Settings.Default.Save();
            }
        }
        public void CloseGPS2Port()
        {
            spGPS2.DataReceived -= sp_DataReceivedGPS2;
            try { spGPS2.Close(); }
            catch (Exception e)
            {
                Log.EventWriter("Closing GPS2 Port" + e.ToString());
                AgLibrary.Localization.UiTranslator.Show(e.Message, "Connection already terminated?");
            }

            spGPS2.Dispose();
        }

        //serial port receive in its own thread
        private void sp_DataReceivedGPS2(object sender, System.IO.Ports.SerialDataReceivedEventArgs e)
        {
            if (spGPS2.IsOpen)
            {
                try
                {
                    string sentence = spGPS2.ReadLine();
                    BeginInvoke((MethodInvoker)(() => ReceiveGPS2Port(sentence)));
                }
                catch (Exception)
                {
                }
            }
        }
        #endregion //--------------------------------------------------------

        public void OpenRtcmPort()
        {
            if (spRtcm.IsOpen)
            {
                //close it first
                CloseRtcmPort(false);
            }

            if (!spRtcm.IsOpen)
            {
                spRtcm.PortName = portNameRtcm;
                spRtcm.BaudRate = baudRateRtcm;
                spRtcm.WriteTimeout = 1000;
            }

            try { spRtcm.Open(); }
            catch (Exception ex)
            {
                Log.EventWriter("Catch - > Serial RTCM Open Fail: " + ex.ToString());
            }

            if (spRtcm.IsOpen)
            {
                //discard any stuff in the buffers
                spRtcm.DiscardOutBuffer();
                spRtcm.DiscardInBuffer();

                Properties.Settings.Default.setPort_portNameRtcm = portNameRtcm;
                Properties.Settings.Default.setPort_baudRateRtcm = baudRateRtcm;
                Properties.Settings.Default.setPort_wasRtcmConnected = true;
                Properties.Settings.Default.Save();
                wasRtcmConnectedLastRun = true;
                wantRtcmPort = true;
            }
        }

        public void CloseRtcmPort(bool byUser = true)
        {
            if (byUser) wantRtcmPort = false;
            try { spRtcm.Close(); }
            catch (Exception e)
            {
                Log.EventWriter("Closing RTCM Port" + e.ToString());
                AgLibrary.Localization.UiTranslator.Show(e.Message, "Connection already terminated?");
            }

            wasRtcmConnectedLastRun = false;
        }
    }//end class
}//end namespace