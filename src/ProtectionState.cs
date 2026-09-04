namespace PrivacyAperture
{
    internal sealed class ProtectionState
    {
        public ProtectionState(bool startProtected)
        {
            ProtectionEnabled = startProtected;
        }

        public bool ProtectionEnabled { get; private set; }

        public bool ManualShield { get; private set; }

        public bool AutomaticShield { get; private set; }

        public bool FullShield
        {
            get { return ManualShield || AutomaticShield; }
        }

        public bool OverlayEnabled
        {
            get { return ProtectionEnabled || FullShield; }
        }

        public void ToggleProtection()
        {
            ProtectionEnabled = !ProtectionEnabled;
            ManualShield = false;
        }

        public void ToggleManualShield()
        {
            if (ManualShield)
            {
                ManualShield = false;
                return;
            }

            ProtectionEnabled = true;
            ManualShield = true;
        }

        public bool TryEnterAutomaticShield()
        {
            if (AutomaticShield || ManualShield)
            {
                return false;
            }

            AutomaticShield = true;
            return true;
        }

        public bool RestoreAutomaticShield()
        {
            if (!AutomaticShield)
            {
                return false;
            }

            AutomaticShield = false;
            return true;
        }
    }
}
