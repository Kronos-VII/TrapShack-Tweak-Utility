namespace TrapShack.Core;

public enum RemoveTier { Ok, Core, Perm, Protected, Optional }

/// <summary>Windows, Store and PC maker apps that can be removed. Tier decides the label shown in the list.</summary>
public sealed record WinAppDef(string Id, string Name, string Desc, string Group, string Appx, string? Store, RemoveTier Tier);

public static class WinAppCatalog
{
    public static readonly WinAppDef[] All =
    {
        new("app-microsoft-microsoft3dviewer", "3D Viewer", "Opens and spins 3D models on your screen", "Windows", "Microsoft.Microsoft3DViewer", "9NBLGGH42THS", RemoveTier.Perm),
        new("app-microsoft-mixedreality-portal", "Mixed Reality Portal", "Sets up Windows Mixed Reality headsets. Recent Windows 11 versions no longer support them", "Windows", "Microsoft.MixedReality.Portal", "9NG1H8B3ZC7M", RemoveTier.Ok),
        new("app-microsoft-bingsearch", "Bing Search", "Adds Bing web results to what Start finds on your PC", "Windows", "Microsoft.BingSearch", "9NZBF4GT040C", RemoveTier.Optional),
        new("app-microsoft-bingnews", "Microsoft News", "Headlines from MSN, sorted by the topics you follow", "Windows", "Microsoft.BingNews", "9WZDNCRFHVFW", RemoveTier.Ok),
        new("app-microsoft-bingweather", "MSN Weather", "The forecast for your town, with rain maps", "Windows", "Microsoft.BingWeather", "9WZDNCRFJ3Q2", RemoveTier.Ok),
        new("app-microsoft-windowscamera", "Camera", "Takes pictures and films with your webcam", "Windows", "Microsoft.WindowsCamera", "9WZDNCRFJBBG", RemoveTier.Core),
        new("app-clipchamp-clipchamp", "Clipchamp", "Cuts and edits videos, and can record your screen", "Windows", "Clipchamp.Clipchamp", "9P1J8S7CCWWT", RemoveTier.Ok),
        new("app-microsoft-windowsalarms", "Alarms & Clock", "Alarms, timers, a stopwatch and clocks around the world", "Windows", "Microsoft.WindowsAlarms", "9WZDNCRFJ3PR", RemoveTier.Core),
        new("app-microsoft-549981c3f5f10", "Cortana", "The old voice assistant. Microsoft has stopped it", "Windows", "Microsoft.549981C3F5F10", "9NFFX4SZZ23L", RemoveTier.Perm),
        new("app-microsoft-gethelp", "Get Help", "Opens Microsoft's support pages and troubleshooters", "Windows", "Microsoft.GetHelp", "9PKDZBMV1H3T", RemoveTier.Core),
        new("app-microsoft-windowscalculator", "Calculator", "A calculator that also does programmer maths and converts units", "Windows", "Microsoft.WindowsCalculator", "9WZDNCRFHVN5", RemoveTier.Core),
        new("app-microsoft-windows-devhome", "Windows Advanced Settings", "Extra settings for people who write software", "Windows", "Microsoft.Windows.DevHome", "9N8MHTPHNGVV", RemoveTier.Ok),
        new("app-microsoftcorporationii-microsoftfamily", "Microsoft Family Safety", "Screen time limits and location sharing for families", "Communication", "MicrosoftCorporationII.MicrosoftFamily", "9PDJDJS743XF", RemoveTier.Ok),
        new("app-microsoft-windowscommunicationsapps", "Mail and Calendar", "The older mail and calendar apps, now followed up by Outlook", "Communication", "microsoft.windowscommunicationsapps", "9WZDNCRFHVQM", RemoveTier.Ok),
        new("app-microsoft-skypeapp", "Skype", "Calls and chats. Microsoft closed the service in 2025", "Communication", "Microsoft.SkypeApp", "9WZDNCRFJ364", RemoveTier.Perm),
        new("app-msteams", "Microsoft Teams", "Chat, calls and meetings for work, school and home", "Communication", "MSTeams", "XP8BT8DW290MPQ", RemoveTier.Ok),
        new("app-microsoft-windowsfeedbackhub", "Feedback Hub", "Where you report a Windows bug or suggest an idea to Microsoft", "Windows", "Microsoft.WindowsFeedbackHub", "9NBLGGH4R32N", RemoveTier.Ok),
        new("app-microsoft-windowsmaps", "Maps", "Maps and directions. No longer in the Microsoft Store", "Windows", "Microsoft.WindowsMaps", "9WZDNCRDTBVB", RemoveTier.Perm),
        new("app-microsoft-windowsterminal", "Terminal", "One window with tabs for PowerShell and Command Prompt", "Windows", "Microsoft.WindowsTerminal", "9N0DX20HK701", RemoveTier.Core),
        new("app-microsoft-microsoftofficehub", "MS 365 Copilot (Office Hub)", "The Microsoft 365 start page: your documents, plus Copilot", "Office", "Microsoft.MicrosoftOfficeHub", "9WZDNCRD29V9", RemoveTier.Ok),
        new("app-microsoft-outlookforwindows", "Outlook for Windows", "The mail and calendar app Windows comes with now", "Office", "Microsoft.OutlookForWindows", "9NRX63209R7B", RemoveTier.Optional),
        new("app-microsoft-mspaint", "Paint 3D", "Draws simple 3D scenes. Microsoft has stopped making it", "Windows", "Microsoft.MSPaint", null, RemoveTier.Perm),
        new("app-microsoft-paint", "Paint", "Windows' own drawing program", "Windows", "Microsoft.Paint", "9PCFS5B6T72H", RemoveTier.Core),
        new("app-microsoft-windows-photos", "Photos", "Shows your pictures and does quick edits", "Windows", "Microsoft.Windows.Photos", "9WZDNCRFJBH4", RemoveTier.Core),
        new("app-microsoft-screensketch", "Snipping Tool", "Takes screenshots and screen recordings (Win+Shift+S)", "Windows", "Microsoft.ScreenSketch", "9MZ95KL8MR0L", RemoveTier.Core),
        new("app-microsoft-people", "People", "An address book. The Store doesn't offer it any more", "Windows", "Microsoft.People", "9NBLGGH10PG8", RemoveTier.Perm),
        new("app-microsoft-powerautomatedesktop", "Power Automate", "Records clicks and typing so the PC can repeat a job for you", "Windows", "Microsoft.PowerAutomateDesktop", "9NFTCH6J7FHV", RemoveTier.Ok),
        new("app-microsoftcorporationii-quickassist", "Quick Assist", "Lets someone you trust see or control your screen to help you", "Windows", "MicrosoftCorporationII.QuickAssist", "9P7BP5VNWKX5", RemoveTier.Ok),
        new("app-microsoft-microsoftsolitairecollection", "Solitaire Collection", "Solitaire and other card games, paid for by adverts", "Games", "Microsoft.MicrosoftSolitaireCollection", "9WZDNCRFHWD2", RemoveTier.Ok),
        new("app-microsoft-gamingapp", "Xbox", "Your PC games, Game Pass and Xbox friends in one app", "Games", "Microsoft.GamingApp|Microsoft.XboxApp", "9MV0B5HZVK9Z", RemoveTier.Ok),
        new("app-microsoft-xboxidentityprovider", "Xbox Identity Provider", "Signs you in to Xbox inside games. Many Store games need it", "Games", "Microsoft.XboxIdentityProvider", "9WZDNCRD1HKW", RemoveTier.Protected),
        new("app-microsoft-xboxgameoverlay", "Xbox Game Bar Plugin", "An old piece of the Game Bar that newer versions don't use", "Games", "Microsoft.XboxGameOverlay", "9NBLGGH537C2", RemoveTier.Perm),
        new("app-microsoft-xbox-tcui", "Xbox Live In-Game Experience", "The Xbox windows games open, such as invites and friend lists", "Games", "Microsoft.Xbox.TCUI", "9NKNC0LD5NN6", RemoveTier.Protected),
        new("app-microsoft-xboxgamingoverlay", "Xbox Game Bar", "The Win+G bar: clips, screenshots, sound and frame rate", "Games", "Microsoft.XboxGamingOverlay", "9NZKPSTSNW4P", RemoveTier.Optional),
        new("app-microsoft-windowsstore", "Microsoft Store", "Where Windows apps are installed and updated from", "Windows", "Microsoft.WindowsStore", "9WZDNCRFJBMP", RemoveTier.Protected),
        new("app-microsoft-zunemusic", "Media Player", "Plays the music and videos saved on your PC", "Media", "Microsoft.ZuneMusic", "9WZDNCRFJ3PT", RemoveTier.Core),
        new("app-microsoft-zunevideo", "Movies & TV", "Plays films and shows bought from Microsoft, and your own video files", "Media", "Microsoft.ZuneVideo", "9WZDNCRFJ3P2", RemoveTier.Ok),
        new("app-microsoft-windowssoundrecorder", "Sound Recorder", "Records from your microphone and trims the result", "Media", "Microsoft.WindowsSoundRecorder", "9WZDNCRFHWKN", RemoveTier.Ok),
        new("app-microsoft-microsoftstickynotes", "Sticky Notes", "Little notes for your desktop, backed up to your account", "Windows", "Microsoft.MicrosoftStickyNotes", "9NBLGGH4QGHW", RemoveTier.Ok),
        new("app-microsoft-getstarted", "Tips", "Shows newcomers around Windows", "Windows", "Microsoft.Getstarted", null, RemoveTier.Perm),
        new("app-microsoft-todos", "To Do: Lists, Tasks & Reminders", "To-do lists and reminders that follow your account", "Windows", "Microsoft.Todos", "9NBLGGH5R558", RemoveTier.Ok),
        new("app-microsoft-windowsnotepad", "Notepad", "The plain text editor, now with tabs", "Windows", "Microsoft.WindowsNotepad", "9MSMLRH6LZF3", RemoveTier.Core),
        new("app-microsoft-yourphone", "Phone Link", "Your phone's messages, calls and photos on the PC", "Windows", "Microsoft.YourPhone", "9NMPJ99VJBWV", RemoveTier.Optional),
        new("app-microsoftwindows-client-aix", "Windows AI Experience", "A Windows component used by its AI features", "AI", "MicrosoftWindows.Client.AIX", null, RemoveTier.Perm),
        new("app-microsoftwindows-client-copilot", "Windows Copilot Client", "The Windows part behind the Copilot button", "AI", "MicrosoftWindows.Client.CoPilot", null, RemoveTier.Perm),
        new("app-microsoft-edge-gameassist", "Edge Game Assist", "A small Edge window over your game, for guides and videos", "AI", "Microsoft.Edge.GameAssist", null, RemoveTier.Perm),
        new("app-microsoft-office-actionsserver", "Office Actions Server", "Runs AI jobs for Office while you do something else", "AI", "Microsoft.Office.ActionsServer", null, RemoveTier.Perm),
        new("app-aimgr", "AI Manager", "Handles the AI requests Office makes on this PC", "AI", "aimgr", null, RemoveTier.Perm),
        new("app-microsoft-writingassistant", "Writing Assistant", "Checks and rephrases your writing in Office with AI", "AI", "Microsoft.WritingAssistant", null, RemoveTier.Perm),
        new("app-windowsworkload-onnxruntimegenai", "AI Workload Packages", "AI models Windows runs on the PC itself, for text in pictures and image search", "AI", "WindowsWorkload.OnnxRuntimeGenAI|WindowsWorkload.SemanticTextSimilarity|WindowsWorkload.ImageSearch|WindowsWorkload.ContentExtraction|WindowsWorkload.ScreenRegionDetection|WindowsWorkload.TextRecognition|WindowsWorkload.ImageContentModeration|WindowsWorkload.ScreenSemanticsOCR|WindowsWorkload.ImageSuperResolution|WindowsWorkload.ObjectErase|WindowsWorkload.ImageDescriptor|WindowsWorkload.PortraitBlur|WindowsWorkload.TextToSpeech|WindowsWorkload.SpeechToText|WindowsWorkload.ImageSegmentation|WindowsWorkload.CreativeFilter|WindowsWorkload.StudioEffects|WindowsWorkload.SubtitleTranslation|WindowsWorkload.Summarization|WindowsWorkload.RewriteTextSuggestion", null, RemoveTier.Perm),
        new("app-microsoftwindows-voiess", "Copilot+ PC AI Packages", "Speech, typing and file AI models that only Copilot+ PCs use", "AI", "MicrosoftWindows.Voiess|MicrosoftWindows.Speion|MicrosoftWindows.Livtop|MicrosoftWindows.InpApp|MicrosoftWindows.Filons", null, RemoveTier.Perm),
        new("app-microsoft-desktopappinstaller", "App Installer", "Installs app packages, and holds winget, which this app uses to install programs", "Windows", "Microsoft.DesktopAppInstaller", "9NBLGGH4NNS1", RemoveTier.Protected),
        new("app-microsoft-office-onenote", "OneNote", "A notebook for typing, handwriting and web clippings", "Office", "Microsoft.Office.OneNote", "XPFFZHVGQWWLHB", RemoveTier.Ok),
        new("app-microsoft-3dbuilder", "3D Builder", "Makes simple 3D shapes. No longer made", "Microsoft apps", "Microsoft.3DBuilder", null, RemoveTier.Perm),
        new("app-microsoft-bingfinance", "Money", "Share prices and money headlines", "Microsoft apps", "Microsoft.BingFinance", "9WZDNCRFHV4V", RemoveTier.Ok),
        new("app-microsoft-bingfoodanddrink", "MSN Food & Drink", "Recipes from MSN. No longer runs", "Microsoft apps", "Microsoft.BingFoodAndDrink", null, RemoveTier.Perm),
        new("app-microsoft-binghealthandfitness", "MSN Health & Fitness", "MSN's exercise and diet tracker. No longer runs", "Microsoft apps", "Microsoft.BingHealthAndFitness", null, RemoveTier.Perm),
        new("app-microsoft-bingsports", "MSN Sports", "Match results from MSN. No longer runs", "Microsoft apps", "Microsoft.BingSports", null, RemoveTier.Perm),
        new("app-microsoft-bingtranslator", "Microsoft Translator", "Translates text and speech. No longer made", "Microsoft apps", "Microsoft.BingTranslator", null, RemoveTier.Perm),
        new("app-microsoft-bingtravel", "MSN Travel", "Trip ideas from MSN. No longer runs", "Microsoft apps", "Microsoft.BingTravel", null, RemoveTier.Perm),
        new("app-xp9cxngppj97xx", "Microsoft Copilot", "Microsoft's AI chat, for questions, writing and pictures", "Microsoft apps", "Microsoft.Copilot", "9NHT9RB2F4HD", RemoveTier.Ok),
        new("app-microsoft-windows-aihub", "Copilot+ AI Hub", "A showcase of what AI can do on a Copilot+ PC", "Microsoft apps", "Microsoft.Windows.AIHub", null, RemoveTier.Ok),
        new("app-microsoft-pcmanager", "PC Manager", "Microsoft's own clean-up and speed-up tool. Some PCs come with it", "Microsoft apps", "Microsoft.PCManager|Microsoft.MicrosoftPCManager", "9PM860492SZD", RemoveTier.Ok),
        new("app-microsoft-messaging", "Operator messages", "Texts from your mobile provider, on PCs with a SIM card", "Microsoft apps", "Microsoft.Messaging", "9WZDNCRFJBQ6", RemoveTier.Ok),
        new("app-microsoft-microsoftjournal", "Journal", "Writing and sketching by hand with a pen", "Microsoft apps", "Microsoft.MicrosoftJournal", "9N318R854RHH", RemoveTier.Ok),
        new("app-microsoft-microsoftpowerbiforwindows", "Power BI", "Business charts and reports", "Microsoft apps", "Microsoft.MicrosoftPowerBIForWindows", "9NBLGGGZLXN1", RemoveTier.Ok),
        new("app-microsoft-networkspeedtest", "Network Speed Test", "Tests how fast your internet is. No longer made", "Microsoft apps", "Microsoft.NetworkSpeedTest", null, RemoveTier.Perm),
        new("app-microsoft-office-sway", "Sway", "Turns text and pictures into a simple web presentation", "Microsoft apps", "Microsoft.Office.Sway", null, RemoveTier.Perm),
        new("app-microsoft-oneconnect", "Mobile Plans", "Sells mobile data for PCs that take a SIM card", "Microsoft apps", "Microsoft.OneConnect", null, RemoveTier.Perm),
        new("app-microsoft-print3d", "Print 3D", "Sends 3D models to a 3D printer. No longer made", "Microsoft apps", "Microsoft.Print3D", null, RemoveTier.Perm),
        new("app-microsoftteams", "Microsoft Teams (Old)", "The earlier home version of Teams", "Microsoft apps", "MicrosoftTeams", null, RemoveTier.Ok),
        new("app-acgmediaplayer", "ACG Player", "A music and video player from the Store", "Third-party apps", "*ACGMediaPlayer*", null, RemoveTier.Ok),
        new("app-actiprosoftwarellc", "Actipro apps (Code Writer)", "Code Writer and other apps by Actipro, for editing code", "Third-party apps", "*ActiproSoftwareLLC*", null, RemoveTier.Ok),
        new("app-adobesystemsincorporated-adobephotoshopexpress", "Adobe Express Photos", "Quick photo fixes and filters by Adobe", "Third-party apps", "*AdobeSystemsIncorporated.AdobePhotoshopExpress*", "9WZDNCRFJ27N", RemoveTier.Ok),
        new("app-amazon-com-amazon", "Amazon", "The Amazon shop as an app", "Third-party apps", "*Amazon.com.Amazon*", null, RemoveTier.Ok),
        new("app-amazonvideo-primevideo", "Prime Video", "Films and series from Amazon", "Third-party apps", "*AmazonVideo.PrimeVideo*", "9P6RC76MSMMJ", RemoveTier.Ok),
        new("app-asphalt8airborne", "Asphalt 8: Airborne", "A fast arcade racer", "Third-party apps", "*Asphalt8Airborne*", null, RemoveTier.Ok),
        new("app-autodesksketchbook", "Autodesk SketchBook", "A drawing app Autodesk no longer updates", "Third-party apps", "*AutodeskSketchBook*", null, RemoveTier.Ok),
        new("app-caesarsslotsfreecasino", "Caesars Casino - Casino Slots Game", "Slot machines with play money", "Third-party apps", "*CaesarsSlotsFreeCasino*", null, RemoveTier.Ok),
        new("app-cookingfever", "Cooking Fever", "Run a kitchen against the clock", "Third-party apps", "*COOKINGFEVER*", null, RemoveTier.Ok),
        new("app-cyberlinkmediasuiteessentials", "CyberLink Media Suite", "CyberLink's video, photo and disc programs, often added by PC makers", "Third-party apps", "*CyberLinkMediaSuiteEssentials*", null, RemoveTier.Ok),
        new("app-disneymagickingdoms", "Disney Magic Kingdoms", "Build your own Disney park", "Third-party apps", "*DisneyMagicKingdoms*", null, RemoveTier.Ok),
        new("app-disney-37853fc22b2ce", "Disney+", "Disney's films and series", "Third-party apps", "*Disney.37853FC22B2CE*", "9NXQXXLFST89", RemoveTier.Ok),
        new("app-drawboardpdf", "Drawboard PDF", "Reads PDFs and lets you write on them with a pen", "Third-party apps", "*DrawboardPDF*", "9WZDNCRFHWQT", RemoveTier.Ok),
        new("app-duolingo-learnlanguagesforfree", "Duolingo", "Short language lessons", "Third-party apps", "*Duolingo-LearnLanguagesforFree*", "9WZDNCRCV5XN", RemoveTier.Ok),
        new("app-facebook-facebook", "Facebook", "Facebook as an app", "Third-party apps", "*FACEBOOK.FACEBOOK*", "9WZDNCRFJ2WL", RemoveTier.Ok),
        new("app-farmville2countryescape", "FarmVille 2: Country Escape", "Grow crops and look after a farm", "Third-party apps", "*FarmVille2CountryEscape*", null, RemoveTier.Ok),
        new("app-flipboard", "Flipboard", "Articles on your interests, laid out in flippable pages", "Third-party apps", "*Flipboard*", null, RemoveTier.Ok),
        new("app-hiddencity", "Hidden City: Hidden Object Adventure", "Find the hidden things in each picture", "Third-party apps", "*HiddenCity*", null, RemoveTier.Ok),
        new("app-hulullc-huluplus", "Hulu", "Hulu's films and series", "Third-party apps", "*HULULLC.HULUPLUS*", null, RemoveTier.Ok),
        new("app-iheartradio", "iHeart: Radio, Music, Podcasts", "Radio stations and podcasts by iHeart", "Third-party apps", "*iHeartRadio*", null, RemoveTier.Ok),
        new("app-facebook-instagram", "Instagram", "Instagram as an app", "Third-party apps", "*Facebook.Instagram*", null, RemoveTier.Perm),
        new("app-king-com-bubblewitch3saga", "Bubble Witch 3 Saga", "Aim, shoot and pop bubbles", "Third-party apps", "*king.com.BubbleWitch3Saga*", "9PHNB71MKR4J", RemoveTier.Ok),
        new("app-king-com-candycrushsaga", "Candy Crush Saga", "Swap sweets to line up three", "Third-party apps", "*king.com.CandyCrushSaga*", "9NBLGGH18846", RemoveTier.Ok),
        new("app-king-com-candycrushsodasaga", "Candy Crush Soda Saga", "The Candy Crush follow-up with bottles of soda", "Third-party apps", "*king.com.CandyCrushSodaSaga*", "9NBLGGH1ZRPV", RemoveTier.Ok),
        new("app-linkedinforwindows", "LinkedIn", "LinkedIn as an app", "Third-party apps", "*LinkedInforWindows*", null, RemoveTier.Ok),
        new("app-marchofempires", "March of Empires", "Build an army and fight other players for land", "Third-party apps", "*MarchofEmpires*", null, RemoveTier.Ok),
        new("app-4df9e0f8-netflix", "Netflix", "Netflix films and series", "Third-party apps", "*4DF9E0F8.Netflix*", "9WZDNCRFJ3TJ", RemoveTier.Ok),
        new("app-nytcrossword", "NYT Crossword", "The daily crossword of the New York Times", "Third-party apps", "*NYTCrossword*", null, RemoveTier.Ok),
        new("app-onecalendar", "One Calendar", "Puts your Google, Outlook and other calendars together", "Third-party apps", "*OneCalendar*", "9WZDNCRDR0SF", RemoveTier.Ok),
        new("app-pandoramediainc", "Pandora", "Pandora's personal radio stations", "Third-party apps", "*PandoraMediaInc*", null, RemoveTier.Ok),
        new("app-phototasticcollage", "Phototastic Collage", "Puts several photos into one picture", "Third-party apps", "*PhototasticCollage*", "9WZDNCRCWFTB", RemoveTier.Ok),
        new("app-picsart-photostudio", "Picsart - Photo Studio", "Filters, stickers and effects for photos", "Third-party apps", "*PicsArt-PhotoStudio*", null, RemoveTier.Ok),
        new("app-polarrphotoeditoracademicedition", "Polarr Pro Photo Editor", "Photo editing with filters and fine colour control", "Third-party apps", "*PolarrPhotoEditorAcademicEdition*", "9NBLGGH6BGX8", RemoveTier.Ok),
        new("app-flaregamesgmbh-royalrevolt", "Royal Revolt! / Royal Revolt 2", "Storm castles at the head of your army", "Third-party apps", "*flaregamesGmbH.RoyalRevolt*", null, RemoveTier.Ok),
        new("app-sidia-livewallpaper", "Samsung Live Wallpaper", "Moving backgrounds for Samsung laptops", "PC maker apps", "*Sidia.LiveWallpaper*", null, RemoveTier.Ok),
        new("app-slingtv", "Sling TV", "Live American TV channels over the internet", "Third-party apps", "*SlingTV*", null, RemoveTier.Ok),
        new("app-spotifyab-spotifymusic", "Spotify", "Spotify, the Microsoft Store version", "Third-party apps", "*SpotifyAB.SpotifyMusic*", "9NCBCSZSJRSB", RemoveTier.Ok),
        new("app-bytedancepte-ltd-tiktok", "TikTok", "TikTok as an app", "Third-party apps", "*BytedancePte.Ltd.TikTok*", null, RemoveTier.Ok),
        new("app-tuneinradio", "TuneIn Radio", "Radio stations from all over the world", "Third-party apps", "*TuneInRadio*", null, RemoveTier.Ok),
        new("app-winzipuniversal", "WinZip Universal", "Opens and makes ZIP files", "Third-party apps", "*WinZipUniversal*", null, RemoveTier.Ok),
        new("app-microsoft-m365companions", "Microsoft 365 Companions", "Small people, files and calendar windows for the taskbar", "Microsoft apps", "Microsoft.M365Companions", null, RemoveTier.Optional),
        new("app-microsoftcorporationii-windows365", "Windows App", "Connects to work PCs and cloud PCs", "Microsoft apps", "MicrosoftCorporationII.Windows365", "9N1F85V9T8BN", RemoveTier.Optional),
        new("app-microsoft-remotedesktop", "Remote Desktop", "The Store app for connecting to another PC. No longer made", "Microsoft apps", "Microsoft.RemoteDesktop", null, RemoveTier.Perm),
        new("app-microsoft-startexperiencesapp", "Start Experiences App", "Fills the news feed in Widgets", "Microsoft apps", "Microsoft.StartExperiencesApp", "9PC1H9VN18CM", RemoveTier.Optional),
        new("app-microsoft-surfacehub", "Surface", "Settings, battery and warranty details for Surface PCs", "Microsoft apps", "Microsoft.SurfaceHub", "9WZDNCRFJB8P", RemoveTier.Optional),
        new("app-microsoft-whiteboard", "Microsoft Whiteboard", "A shared drawing board for meetings and lessons", "Microsoft apps", "Microsoft.Whiteboard", null, RemoveTier.Perm),
        new("app-microsoft-xboxspeechtotextoverlay", "Game Speech Window", "Reads game chat aloud and writes down what others say", "Microsoft apps", "Microsoft.XboxSpeechToTextOverlay", "9P086NHDNB9W", RemoveTier.Ok),
        new("app-microsoftwindows-crossdevice", "Mobile devices", "Lets File Explorer and video calls use your phone's files and camera", "Microsoft apps", "MicrosoftWindows.CrossDevice", "9NTXGKQ8P7N0", RemoveTier.Optional),
        new("app-microsoftwindows-client-webexperience", "Windows Widgets", "The Widgets board on the taskbar", "Microsoft apps", "MicrosoftWindows.Client.WebExperience", "9MSSGKG348SP", RemoveTier.Optional),
        new("app-microsoft-widgetsplatformruntime", "Widgets Platform Runtime", "A part Widgets can't run without", "Microsoft apps", "Microsoft.WidgetsPlatformRuntime", "9N3RK8ZV2ZR8", RemoveTier.Optional),
        new("app-ad2f1837-omencommandcenter", "HP OMEN Gaming Hub", "Fans, lighting and performance of HP OMEN PCs", "PC maker apps", "*AD2F1837.OMENCommandCenter*", "9NQDW009T0T5", RemoveTier.Optional),
        new("app-acerincorporated-acercarecenters", "Acer Care Center", "Check-ups, updates and support for Acer PCs", "PC maker apps", "*AcerIncorporated.AcerCareCenterS*", "9P8BB54NQNQ4", RemoveTier.Optional),
        new("app-b9eced6f-asuspcassistant", "MyASUS", "Battery, fan and support settings for ASUS PCs", "PC maker apps", "*B9ECED6F.ASUSPCAssistant*", "9N7R5S6B0ZZH", RemoveTier.Optional),
        new("app-b9eced6f-glidex", "ASUS GlideX", "Uses a phone or tablet as another screen for an ASUS PC", "PC maker apps", "*B9ECED6F.Glidex*", "9PLH2SV1DVK5", RemoveTier.Optional),
        new("app-samsungelectronicscoltd-samsungquickshare", "Samsung Quick Share", "Sends files to Samsung phones and tablets close by", "PC maker apps", "*SAMSUNGELECTRONICSCoLtd.SamsungQuickShare*", "9PCTGDFXVZLJ", RemoveTier.Optional),
        new("app-9426micro-starinternation-msicenter", "MSI Center", "Fans, lighting and performance of MSI PCs", "PC maker apps", "*9426MICRO-STARINTERNATION.MSICenter*", "9NVMNJCR03XV", RemoveTier.Optional),
        new("app-samsungelectronicsco-ltd-pcgallery", "Samsung Gallery", "Your photos and videos in Samsung's own viewer", "PC maker apps", "*SAMSUNGELECTRONICSCO.LTD.PCGallery*", "9NBLGGH4N9R9", RemoveTier.Optional),
        new("app-samsungelectronicscoltd-samsungflux", "Samsung Flow", "Links a Samsung phone or tablet with this PC", "PC maker apps", "*SAMSUNGELECTRONICSCoLtd.SamsungFlux*", "9NBLGGH5GB0M", RemoveTier.Optional),
        new("app-samsungelectronicscoltd-samsungnotes", "Samsung Notes", "Samsung's notebook, with pen support", "PC maker apps", "*SAMSUNGELECTRONICSCoLtd.SamsungNotes*", "9NBLGGH43VHV", RemoveTier.Optional),
        new("app-b9eced6f-screenpadmaster", "ASUS ScreenXpert", "Arranges windows on ASUS laptops with a second screen", "PC maker apps", "*B9ECED6F.ScreenPadMaster*", "9N5RFFGFHHP6", RemoveTier.Optional),
        new("app-samsungelectronicsco-ltd-samsungstudio", "Samsung Studio", "Samsung's video cutter", "PC maker apps", "*SAMSUNGELECTRONICSCO.LTD.SamsungStudio*", "9P312B4TZFFH", RemoveTier.Optional),
        new("app-samsungelectronicsco-ltd-samsungscreenrecording", "Samsung Screen recorder", "Films what happens on your screen, with your webcam if you like", "PC maker apps", "*SAMSUNGELECTRONICSCO.LTD.SamsungScreenRecording*", "9P5025MM7WDT", RemoveTier.Optional),
        new("app-samsungelectronicsco-ltd-bixby", "Samsung Bixby", "Samsung's voice assistant", "PC maker apps", "*SAMSUNGELECTRONICSCO.LTD.Bixby*", "9PHBJM786KWX", RemoveTier.Optional),
        new("app-samsungelectronicsco-ltd-samsungwelcome", "Samsung Galaxy Book Experience", "A tour of your Galaxy Book, and its other Samsung apps", "PC maker apps", "*SAMSUNGELECTRONICSCO.LTD.SamsungWelcome*", "9P7QF37HPMGX", RemoveTier.Optional),
        new("app-samsungelectronicsco-ltd-smartthingswindows", "Samsung SmartThings", "Runs your smart lights, plugs and Samsung appliances", "PC maker apps", "*SAMSUNGELECTRONICSCO.LTD.SmartThingsWindows*", "9N3ZBH5V7HX6", RemoveTier.Optional),
        new("app-samsungelectronicscoltd-multicontrol", "Samsung Multi control", "One keyboard and mouse for the laptop and a Galaxy tablet or phone", "PC maker apps", "*SAMSUNGELECTRONICSCoLtd.MultiControl*", "9N3L4FZ03Q99", RemoveTier.Optional),
        new("app-samsungelectronicscoltd-secondscreen", "Samsung Second screen", "Turns a Galaxy tablet into an extra monitor", "PC maker apps", "*SAMSUNGELECTRONICSCoLtd.SecondScreen*", "9PLTXW5DX5KB", RemoveTier.Optional),
        new("app-samsungelectronicsco-ltd-penup", "Samsung PENUP", "Colouring pages and drawings shared by Samsung users", "PC maker apps", "*SAMSUNGELECTRONICSCO.LTD.PENUP*", "9MVFWM67008Z", RemoveTier.Optional),
        new("app-9426micro-starinternation-businesscenter", "MSI Center Pro", "The office edition of MSI Center", "PC maker apps", "*9426MICRO-STARINTERNATION.BusinessCenter*", "9NQ4LGT81KGC", RemoveTier.Optional),
        new("app-acerincorporated-acerregistration", "Acer Product Registration", "Registers your Acer PC for its warranty", "PC maker apps", "*AcerIncorporated.AcerRegistration*", "9P5S8GL5498P", RemoveTier.Optional),
        new("app-e0469640-smartappearance", "Lenovo Smart Appearance", "Lighting and background effects for your webcam on Lenovo PCs", "PC maker apps", "*E0469640.SmartAppearance*", "9NRLFDZ54PZB", RemoveTier.Optional),
        new("app-lgelectronics-lgmonitorapp", "LG Monitor App Installer", "Sets up LG's monitor software. Windows Update can bring it back while an LG screen is plugged in", "PC maker apps", "*LGElectronics.LGMonitorApp*", "9PM9N6F47JB8", RemoveTier.Optional),
        new("app-ad2f1837-hpaiexperiencecenter", "HP AI Experience Center", "HP's introduction to its AI PCs", "PC maker apps", "*AD2F1837.HPAIExperienceCenter*", null, RemoveTier.Perm),
        new("app-ad2f1837-hpconnectedmusic", "HP Connected Music", "An old HP music player", "PC maker apps", "*AD2F1837.HPConnectedMusic*", null, RemoveTier.Perm),
        new("app-ad2f1837-hpconnectedphotopoweredbysnapfish", "HP Connected Photo", "An old HP app for ordering photo prints", "PC maker apps", "*AD2F1837.HPConnectedPhotopoweredbySnapfish*", null, RemoveTier.Perm),
        new("app-ad2f1837-hpdesktopsupportutilities", "HP Desktop Support Utilities", "Shows which HP model you have, for when support asks", "PC maker apps", "*AD2F1837.HPDesktopSupportUtilities*", "9PHBC65ZG12V", RemoveTier.Optional),
        new("app-ad2f1837-hpeasyclean", "HP Easy Clean", "Locks the keyboard and touchpad for a moment so you can wipe them", "PC maker apps", "*AD2F1837.HPEasyClean*", "9MTXCHS4NCKC", RemoveTier.Optional),
        new("app-ad2f1837-hpfileviewer", "HP File Viewer", "Opens files with HP's own viewer", "PC maker apps", "*AD2F1837.HPFileViewer*", null, RemoveTier.Perm),
        new("app-ad2f1837-hpjumpstarts", "HP JumpStarts", "First steps on a new HP PC", "PC maker apps", "*AD2F1837.HPJumpStarts*", null, RemoveTier.Perm),
        new("app-ad2f1837-hppchardwarediagnosticswindows", "HP PC Hardware Diagnostics Windows", "Tests the memory, drive and other parts of an HP PC", "PC maker apps", "*AD2F1837.HPPCHardwareDiagnosticsWindows*", "9P4PNDG7L782", RemoveTier.Optional),
        new("app-ad2f1837-hppowermanager", "HP Power Manager", "Battery condition and charging limits on HP laptops", "PC maker apps", "*AD2F1837.HPPowerManager*", null, RemoveTier.Perm),
        new("app-ad2f1837-hpprintercontrol", "HP Smart", "Sets up and uses HP printers and scanners", "PC maker apps", "*AD2F1837.HPPrinterControl*", "9WZDNCRFHWLH", RemoveTier.Optional),
        new("app-ad2f1837-hpprivacysettings", "HP PC Privacy Settings", "Decides what HP's programs may collect", "PC maker apps", "*AD2F1837.HPPrivacySettings*", "9PBDPVGF6TV3", RemoveTier.Optional),
        new("app-ad2f1837-hpquickdrop", "HP QuickDrop", "Sent files between a phone and an HP PC. HP has stopped it", "PC maker apps", "*AD2F1837.HPQuickDrop*", null, RemoveTier.Perm),
        new("app-ad2f1837-hpquicktouch", "HP QuickTouch", "A small part of HP's own software", "PC maker apps", "*AD2F1837.HPQuickTouch*", null, RemoveTier.Optional),
        new("app-ad2f1837-hpregistration", "HP Registration", "Registers your HP PC for its warranty", "PC maker apps", "*AD2F1837.HPRegistration*", null, RemoveTier.Perm),
        new("app-ad2f1837-hpsupportassistant", "HP Support Assistant", "Finds drivers and fixes for HP PCs", "PC maker apps", "*AD2F1837.HPSupportAssistant*", "9WZDNCRDRBFB", RemoveTier.Optional),
        new("app-ad2f1837-hpsureshieldai", "HP Sure Shield AI", "Part of HP's security software", "PC maker apps", "*AD2F1837.HPSureShieldAI*", null, RemoveTier.Optional),
        new("app-ad2f1837-hpsysteminformation", "HP System Information", "Lists the model and serial number of your HP PC", "PC maker apps", "*AD2F1837.HPSystemInformation*", "9MTKLT3PWWN1", RemoveTier.Optional),
        new("app-ad2f1837-hpwelcome", "HP Welcome", "Greets you on a new HP PC", "PC maker apps", "*AD2F1837.HPWelcome*", null, RemoveTier.Perm),
        new("app-ad2f1837-hpworkwell", "HP WorkWell", "Reminded you to take a break. HP has stopped it", "PC maker apps", "*AD2F1837.HPWorkWell*", null, RemoveTier.Perm),
        new("app-ad2f1837-myhp", "HP", "The main app for HP PCs: settings, support and accessories", "PC maker apps", "*AD2F1837.myHP*", "9N9PHDT62W94", RemoveTier.Optional),
        new("app-e046963f-lenovocompanion", "Lenovo Vantage", "Updates, battery and hardware settings for Lenovo PCs", "PC maker apps", "*E046963F.LenovoCompanion*", "9WZDNCRFJ4MV", RemoveTier.Optional),
        new("app-lenovocompanylimited-lenovovantageservice", "Lenovo Vantage Service", "The part of Lenovo Vantage that runs in the background", "PC maker apps", "*LenovoCompanyLimited.LenovoVantageService*", null, RemoveTier.Optional),
        new("app-dellinc-dellsupportassistforpcs", "Dell SupportAssist", "Check-ups, drivers and support for Dell PCs", "PC maker apps", "*DellInc.DellSupportAssistforPCs*", null, RemoveTier.Perm),
        new("app-dellinc-delldigitaldelivery", "Dell Digital Delivery", "Downloads the programs you bought together with a Dell PC", "PC maker apps", "*DellInc.DellDigitalDelivery*", "9PPRLNT023WC", RemoveTier.Optional),
        new("app-dellinc-dellmobileconnect", "Dell Mobile Connect", "Linked a phone to a Dell PC. Dell has stopped it", "PC maker apps", "*DellInc.DellMobileConnect*", null, RemoveTier.Optional),
    };

    /// <summary>Apps picked by "Pick the safe ones": removing them is safe for everyone and they can come back from the Store.</summary>
    public static readonly HashSet<string> SafePick = new(StringComparer.OrdinalIgnoreCase)
    {
        "4DF9E0F8.Netflix",
        "ACGMediaPlayer",
        "ActiproSoftwareLLC",
        "AdobeSystemsIncorporated.AdobePhotoshopExpress",
        "Amazon.com.Amazon",
        "AmazonVideo.PrimeVideo",
        "Asphalt8Airborne",
        "AutodeskSketchBook",
        "BytedancePte.Ltd.TikTok",
        "CaesarsSlotsFreeCasino",
        "Clipchamp.Clipchamp",
        "COOKINGFEVER",
        "CyberLinkMediaSuiteEssentials",
        "Disney.37853FC22B2CE",
        "DisneyMagicKingdoms",
        "DrawboardPDF",
        "Duolingo-LearnLanguagesforFree",
        "FACEBOOK.FACEBOOK",
        "Facebook.Instagram",
        "FarmVille2CountryEscape",
        "flaregamesGmbH.RoyalRevolt",
        "Flipboard",
        "HiddenCity",
        "HULULLC.HULUPLUS",
        "iHeartRadio",
        "king.com.BubbleWitch3Saga",
        "king.com.CandyCrushSaga",
        "king.com.CandyCrushSodaSaga",
        "LinkedInforWindows",
        "MarchofEmpires",
        "Microsoft.3DBuilder",
        "Microsoft.549981C3F5F10",
        "Microsoft.BingFinance",
        "Microsoft.BingFoodAndDrink",
        "Microsoft.BingHealthAndFitness",
        "Microsoft.BingNews",
        "Microsoft.BingSports",
        "Microsoft.BingTranslator",
        "Microsoft.BingTravel",
        "Microsoft.BingWeather",
        "Microsoft.Copilot",
        "Microsoft.Getstarted",
        "Microsoft.Messaging",
        "Microsoft.Microsoft3DViewer",
        "Microsoft.MicrosoftJournal",
        "Microsoft.MicrosoftOfficeHub",
        "Microsoft.MicrosoftPCManager",
        "Microsoft.MicrosoftPowerBIForWindows",
        "Microsoft.MicrosoftSolitaireCollection",
        "Microsoft.MicrosoftStickyNotes",
        "Microsoft.MixedReality.Portal",
        "Microsoft.NetworkSpeedTest",
        "Microsoft.Office.OneNote",
        "Microsoft.Office.Sway",
        "Microsoft.OneConnect",
        "Microsoft.PCManager",
        "Microsoft.PowerAutomateDesktop",
        "Microsoft.Print3D",
        "Microsoft.SkypeApp",
        "Microsoft.Todos",
        "Microsoft.Windows.AIHub",
        "Microsoft.Windows.DevHome",
        "Microsoft.WindowsAlarms",
        "Microsoft.WindowsFeedbackHub",
        "Microsoft.WindowsMaps",
        "Microsoft.WindowsSoundRecorder",
        "Microsoft.XboxApp",
        "Microsoft.ZuneVideo",
        "MicrosoftCorporationII.MicrosoftFamily",
        "MicrosoftCorporationII.QuickAssist",
        "MicrosoftTeams",
        "MSTeams",
        "NYTCrossword",
        "OneCalendar",
        "PandoraMediaInc",
        "PhototasticCollage",
        "PicsArt-PhotoStudio",
        "PolarrPhotoEditorAcademicEdition",
        "Sidia.LiveWallpaper",
        "SlingTV",
        "SpotifyAB.SpotifyMusic",
        "TuneInRadio",
        "WinZipUniversal",
    };

    /// <summary>On the safe list, not a core or optional app, and nothing the user would notice stops working.</summary>
    public static bool IsSafePick(WinAppDef d)
    {
        if (d.Tier is not (RemoveTier.Ok or RemoveTier.Perm)) return false;
        var names = d.Appx.Split('|').Select(a => a.Trim('*')).ToList();
        return names.Any(SafePick.Contains) && !names.Any(Warnings.ContainsKey);
    }

    /// <summary>Microsoft's own apps that Windows doesn't bring along: whoever has one chose it, or their PC's maker did.</summary>
    static readonly HashSet<string> Chosen = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.PCManager", "Microsoft.MicrosoftPCManager", "Microsoft.MicrosoftJournal", "Microsoft.MicrosoftPowerBIForWindows",
        "Microsoft.NetworkSpeedTest", "Microsoft.BingTranslator",
    };

    /// <summary>
    /// An app someone may well have installed themselves, such as Spotify. Windows keeps a list of the apps it sets up for
    /// every new account; one on that list came with the PC.
    /// </summary>
    public static bool MayBeYours(WinAppDef d, IReadOnlyCollection<string> cameWithWindows)
    {
        var names = d.Appx.Split('|');
        if (d.Group != "Third-party apps" && !names.Any(n => Chosen.Contains(n.Trim('*')))) return false;
        return !names.Any(n => cameWithWindows.Any(c => n.Contains('*') ? c.Contains(n.Trim('*'), StringComparison.OrdinalIgnoreCase) : c.Equals(n, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The apps Windows sets up for every new account, by package name. Empty when it can't be read.</summary>
    public static HashSet<string> CameWithWindows()
    {
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications");
            foreach (var full in k?.GetSubKeyNames() ?? Array.Empty<string>()) all.Add(full.Split('_')[0]);
        }
        catch (Exception ex) { Log.Error("The list of apps that came with Windows couldn't be read: " + ex.Message); }
        return all;
    }

    /// <summary>
    /// What stops working when an app is removed, in plain words. Shown on the tile and again, in full, before anything
    /// is removed, so nobody removes something they rely on by accident.
    /// </summary>
    static readonly Dictionary<string, string> Warnings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Microsoft.GamingApp"] = "Game Pass and Microsoft Store PC games need the Xbox app to install, update and sometimes launch.",
        ["Microsoft.XboxGamingOverlay"] = "Win+G, game clips, screenshots and the performance overlay stop working. Some games use it for Xbox sign-in pop-ups.",
        ["Microsoft.XboxGameOverlay"] = "Part of Game Bar. Older games use it for Xbox sign-in pop-ups.",
        ["MicrosoftWindows.Client.WebExperience"] = "The Widgets board on the taskbar stops working.",
        ["Microsoft.WidgetsPlatformRuntime"] = "Widgets and app widgets stop working.",
        ["Microsoft.StartExperiencesApp"] = "Powers parts of the Start menu on newer Windows 11 builds. Removing it can break Start's phone and recommendation panels.",
        ["MicrosoftWindows.CrossDevice"] = "Phone Link, the phone panel in Start and sharing with your phone stop working.",
        ["Microsoft.YourPhone"] = "Phone Link stops working: no texts, calls or photos from your phone on this PC.",
        ["Microsoft.Windows.Photos"] = "Pictures lose their default viewer until you install another one.",
        ["Microsoft.ZuneMusic"] = "Music and many video files lose their default player.",
        ["Microsoft.ScreenSketch"] = "Win+Shift+S and the Print Screen key stop taking screenshots.",
        ["Microsoft.WindowsNotepad"] = "Text files lose their default editor.",
        ["Microsoft.WindowsTerminal"] = "The Terminal app and \"Open in Terminal\" go away. Command Prompt and PowerShell still work.",
        ["Microsoft.WindowsCalculator"] = "There is no calculator until you reinstall it from the Store.",
        ["Microsoft.WindowsCamera"] = "The Camera app goes away. Webcams keep working in other apps.",
        ["Microsoft.Paint"] = "Paint goes away, and images can't be opened in it.",
        ["Microsoft.WindowsAlarms"] = "Alarms, timers and Clock focus sessions go away.",
        ["Microsoft.GetHelp"] = "Windows troubleshooters that open Get Help stop working.",
        ["MicrosoftCorporationII.QuickAssist"] = "You can't get remote help from someone through Quick Assist.",
        ["Microsoft.OutlookForWindows"] = "The new Outlook goes away. Classic Outlook from Microsoft 365 isn't affected.",
        ["Microsoft.BingSearch"] = "Web results in Windows Search stop working.",
        ["Microsoft.SurfaceHub"] = "Surface devices use this app for pen, battery and device settings.",
        ["Microsoft.RemoteDesktop"] = "You can't connect to other PCs with this Remote Desktop app.",
        ["MicrosoftCorporationII.Windows365"] = "You can't connect to Windows 365 or Azure cloud PCs with it.",
        ["Microsoft.Windows.DevHome"] = "The Advanced settings page for developers goes away.",
    };

    /// <summary>The same reasons in a few words, for the label on the row.</summary>
    static readonly Dictionary<string, string> Reasons = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Microsoft.GamingApp"] = "Game Pass needs it",
        ["Microsoft.XboxGamingOverlay"] = "Clips and Win+G",
        ["Microsoft.XboxGameOverlay"] = "Older Xbox games",
        ["MicrosoftWindows.Client.WebExperience"] = "Runs Widgets",
        ["Microsoft.WidgetsPlatformRuntime"] = "Runs Widgets",
        ["Microsoft.StartExperiencesApp"] = "Part of Start",
        ["MicrosoftWindows.CrossDevice"] = "Links your phone",
        ["Microsoft.YourPhone"] = "Links your phone",
        ["Microsoft.Windows.Photos"] = "Opens your pictures",
        ["Microsoft.ZuneMusic"] = "Plays music and video",
        ["Microsoft.ScreenSketch"] = "Takes screenshots",
        ["Microsoft.WindowsNotepad"] = "Opens text files",
        ["Microsoft.WindowsTerminal"] = "Opens Terminal",
        ["Microsoft.WindowsCalculator"] = "The only calculator",
        ["Microsoft.WindowsCamera"] = "The Camera app",
        ["Microsoft.Paint"] = "Edits pictures",
        ["Microsoft.WindowsAlarms"] = "Alarms and timers",
        ["Microsoft.GetHelp"] = "Runs troubleshooters",
        ["MicrosoftCorporationII.QuickAssist"] = "Remote help",
        ["Microsoft.OutlookForWindows"] = "Your email app",
        ["Microsoft.BingSearch"] = "Web results in search",
        ["Microsoft.SurfaceHub"] = "Surface settings",
        ["Microsoft.RemoteDesktop"] = "Connects to other PCs",
        ["MicrosoftCorporationII.Windows365"] = "Connects to cloud PCs",
        ["Microsoft.Windows.DevHome"] = "Developer settings",
    };

    /// <summary>Why an app has a warning, in a few words.</summary>
    public static string ReasonFor(WinAppDef d)
    {
        foreach (var raw in d.Appx.Split('|'))
            if (Reasons.TryGetValue(raw.Trim('*'), out var why)) return why;
        return d.Group == "PC maker apps" ? "Your PC maker's app" : "";
    }

    const string PermWarning = "The Microsoft Store no longer offers this, so once it is removed it can't be reinstalled from there.";

    /// <summary>What stops working when an app that can't be reinstalled goes, or null when nothing noticeable does.</summary>
    public static string? LossOf(WinAppDef d) => WarningFor(d) is { } w && w != PermWarning ? w : null;

    public static string? WarningFor(WinAppDef d)
    {
        foreach (var raw in d.Appx.Split('|'))
            if (Warnings.TryGetValue(raw.Trim('*'), out var w)) return w;
        if (d.Group == "PC maker apps" && !IsSafePick(d))   // a wallpaper runs no fans
            return "Your PC maker's app. It can handle drivers, firmware, fan or battery settings. Only remove it if you don't use it.";
        if (d.Tier == RemoveTier.Perm)
            return PermWarning;
        return null;
    }
}
