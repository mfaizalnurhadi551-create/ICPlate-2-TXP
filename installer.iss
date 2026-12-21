[Setup]
AppName=iCPlate2 XT QC Logger
AppVersion=1.0.0
DefaultDirName={autopf}\iCPlate2 XT QC Logger
DefaultGroupName=iCPlate2 XT QC Logger
OutputDir=dist
OutputBaseFilename=iCPlate2_XT_QC_Setup_1.0.0
Compression=lzma
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "dist\icplate2-xt-qc.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\iCPlate2 XT QC Logger"; Filename: "{app}\icplate2-xt-qc.exe"
Name: "{autodesktop}\iCPlate2 XT QC Logger"; Filename: "{app}\icplate2-xt-qc.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Buat shortcut di Desktop"; GroupDescription: "Tambahan:"

[Run]
Filename: "{app}\icplate2-xt-qc.exe"; Description: "Jalankan iCPlate2 XT QC Logger"; Flags: nowait postinstall skipifsilent
