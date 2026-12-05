using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Локализация. Языки - текстовые файлы в Assets/Resources/Localization, имя файла - код языка
// (en.txt, ru.txt, de.txt...). Чтобы добавить язык, достаточно положить туда новый файл: код
// трогать не нужно, кнопка языка на экране выбора машины подхватит его сама.
//
// Формат файла - строки "ключ = текст":
//   @name = English            имя языка для кнопки выбора (обязательная служебная строка)
//   # комментарий
//   select.title = CHOOSE YOUR CAR
//   rent.left = CAR TIME {0}:{1:00}     подстановки {0}, {1} - как в string.Format
//   \n в тексте - перенос строки; текст в кавычках сохраняет пробелы по краям.
// Для языков с иероглифами или другой письменностью (китайский, арабский...) понадобится ещё
// шрифт с этими символами в цепочке запасных шрифтов TextMesh Pro.
// Ключа нет в выбранном языке - берётся английский (основной язык игры), нет и там - сам ключ.
//
// Язык при запуске: выбранный игроком раньше (кнопка на экране выбора машины) > английский.
// DetectSystemLanguage = true - вместо английского сначала пробуется язык браузера/системы (в WebGL
// Unity берёт его из браузера), если для него есть файл. Интерфейс строится до инициализации
// CrazyGames SDK, поэтому выбор хранится в PlayerPrefs, а не в сохранениях площадки.
public static class Loc
{
    public const string DefaultLanguage = "en";
    const string Folder = "Localization";
    const string SaveKey = "arena_language";
    static readonly bool DetectSystemLanguage = false;

    public struct LanguageInfo
    {
        public string code;
        public string name;
    }

    static readonly Dictionary<string, string> current = new Dictionary<string, string>();
    static readonly Dictionary<string, string> fallback = new Dictionary<string, string>();
    static List<LanguageInfo> languages;
    static bool initialized;

    public static string Language { get; private set; } = DefaultLanguage;

    // Все языки, для которых есть файл, - английский первым, остальные по коду.
    public static IReadOnlyList<LanguageInfo> Languages
    {
        get
        {
            if(languages == null) DiscoverLanguages();
            return languages;
        }
    }

    // Текст по ключу.
    public static string T(string key)
    {
        EnsureInitialized();
        if(current.TryGetValue(key, out string value)) return value;
        if(fallback.TryGetValue(key, out value)) return value;
        return key;
    }

    // Текст по ключу с подстановками {0}, {1}...
    public static string F(string key, params object[] args)
    {
        return string.Format(CultureInfo.InvariantCulture, T(key), args);
    }

    public static bool Has(string key)
    {
        EnsureInitialized();
        return current.ContainsKey(key) || fallback.ContainsKey(key);
    }

    // Имя машины для экрана: ключ car.<имя объекта>, без перевода - само имя объекта.
    public static string CarName(string car) => Has("car." + car) ? T("car." + car) : car;

    // Выбор языка игроком (запоминается).
    public static void SetLanguage(string code)
    {
        initialized = true;
        Load(code);
        PlayerPrefs.SetString(SaveKey, Language);
        PlayerPrefs.Save();
    }

    // Язык определяется один раз - при первом обращении.
    public static void EnsureInitialized()
    {
        if(initialized) return;
        initialized = true;
        Load(PickLanguage());
    }

    static string PickLanguage()
    {
        string saved = PlayerPrefs.GetString(SaveKey, "");
        if(Exists(saved)) return saved;
        if(!DetectSystemLanguage) return DefaultLanguage;
        string system = SystemLanguageCode(Application.systemLanguage);
        return Exists(system) ? system : DefaultLanguage;
    }

    static bool Exists(string code)
    {
        if(string.IsNullOrEmpty(code)) return false;
        foreach(LanguageInfo language in Languages){
            if(language.code == code) return true;
        }
        return false;
    }

    static void Load(string code)
    {
        if(!Exists(code)) code = DefaultLanguage;
        Language = code;
        Parse(code, current);
        if(fallback.Count == 0) Parse(DefaultLanguage, fallback);
    }

    static void DiscoverLanguages()
    {
        languages = new List<LanguageInfo>();
        foreach(TextAsset file in Resources.LoadAll<TextAsset>(Folder)){
            var table = new Dictionary<string, string>();
            ParseText(file.text, table);
            languages.Add(new LanguageInfo{ code = file.name, name = table.TryGetValue("@name", out string n) ? n : file.name });
            Resources.UnloadAsset(file);
        }
        languages.Sort((a, b) => a.code == DefaultLanguage ? -1 : b.code == DefaultLanguage ? 1 : string.CompareOrdinal(a.code, b.code));
    }

    static void Parse(string code, Dictionary<string, string> table)
    {
        table.Clear();
        var file = Resources.Load<TextAsset>(Folder + "/" + code);
        if(file == null){
            Debug.LogWarning("Loc: нет файла языка Resources/" + Folder + "/" + code);
            return;
        }
        ParseText(file.text, table);
        Resources.UnloadAsset(file);
    }

    static void ParseText(string text, Dictionary<string, string> table)
    {
        foreach(string raw in text.Split('\n')){
            string line = raw.Trim();
            if(line.Length == 0 || line[0] == '#') continue;
            int eq = line.IndexOf('=');
            if(eq <= 0) continue;
            string key = line.Substring(0, eq).Trim();
            string value = line.Substring(eq + 1).Trim();
            // В кавычках - чтобы сохранить пробелы по краям: special.no_mines = " · NO MINES".
            if(value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"') value = value.Substring(1, value.Length - 2);
            value = value.Replace("\\n", "\n");
            table[key] = value;
        }
    }

    static string SystemLanguageCode(SystemLanguage language)
    {
        switch(language){
            case SystemLanguage.Russian: return "ru";
            case SystemLanguage.Ukrainian: return "uk";
            case SystemLanguage.Belarusian: return "be";
            case SystemLanguage.German: return "de";
            case SystemLanguage.French: return "fr";
            case SystemLanguage.Spanish: return "es";
            case SystemLanguage.Portuguese: return "pt";
            case SystemLanguage.Italian: return "it";
            case SystemLanguage.Polish: return "pl";
            case SystemLanguage.Turkish: return "tr";
            case SystemLanguage.Dutch: return "nl";
            case SystemLanguage.Japanese: return "ja";
            case SystemLanguage.Korean: return "ko";
            case SystemLanguage.Chinese: case SystemLanguage.ChineseSimplified: return "zh";
            case SystemLanguage.ChineseTraditional: return "zh-tw";
            case SystemLanguage.Indonesian: return "id";
            case SystemLanguage.Vietnamese: return "vi";
            case SystemLanguage.Arabic: return "ar";
            default: return DefaultLanguage;
        }
    }
}
