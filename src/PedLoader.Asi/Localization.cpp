#include "Localization.h"

#include <string>
#include <vector>

// Arabic shaping and right-to-left ordering are done by DirectWrite through the
// gtaunitext overlay: GTA's own font has no Arabic glyphs, so the text has to be
// drawn by us. Strings below are stored in logical order, exactly as read.
namespace
{
    const char* g_tables[7][static_cast<int>(Str::Count)] =
    {
        // English
        {
            "Peds", "Spawned", "Settings", "Update",

            "PEDS", "ACTIONS", "Spawn near me", "Spawn with no clothes", "Play as this ped",
            "Make follower (comes along)", "Make guard (protects you)", "Dismiss", "Back",

            "Search", "type to search", "No peds installed. Run PedLoader.Install.exe.",
            "Nothing matches", "Nothing spawned yet", "Loading model...", "Spawned",
            "Failed. See PedLoader.log", "Timed out. Model is not registered.",
            "now follows you.", "is now your guard.", "was dismissed.",
            "follower", "guard",
            "Enter menu    Ctrl+Enter play as    Left/Right tabs",
            "Enter select    Backspace back",
            "Left/Right change    Enter edit    Backspace back",
            "Enter actions    Left/Right tabs",
            "You are now playing as", "Naked only affects component peds",

            "m away", "Look at this ped", "Delete this ped", "Delete all spawned", "Ped deleted.",

            "Language", "Accent colour", "Text colour", "Show ped hints", "Save settings", "Saved.",
            "On", "Off", "Red", "Green", "Blue", "Left/Right adjust, Up/Down channel, Enter save",

            "Invincible", "Give all weapons", "Play animation", "ANIMATIONS",
            "Camera zoom", "Camera motion", "Static", "Slow bob",
            "dead", "(now invincible)", "(no longer invincible)", "(has weapons now)", "(playing)",
            "Spawn naked as follower", "Spawn naked as guard", "Set voice", "VOICE", "Background colour",

            "Spawn at startup", "Reset colours (black / white)", "Colours reset to black and white.",
            "Left/Right previews the voice",

            "Blocked, failed before", "Spawn limit reached", "Skipped: unsafe ped",
            "Model not registered", "Remove clothes (if supported)"
        },
        // Arabic
        {
            "الشخصيات", "المحضرون", "الإعدادات", "تحديث",

            "الشخصيات", "الإجراءات", "إحضار قربي", "إحضار بدون ملابس", "اللعب بهذه الشخصية",
            "اجعله مرافقاً", "اجعله حارساً", "إقالة", "رجوع",

            "بحث", "اكتب للبحث", "لا توجد شخصيات. شغّل PedLoader.Install.exe",
            "لا نتائج", "لم تحضر أي شخصية بعد", "جارٍ تحميل النموذج...", "تم الإحضار",
            "فشل. راجع PedLoader.log", "انتهى الوقت. النموذج غير مسجل.",
            "يتبعك الآن.", "أصبح حارسك.", "تمت إقالته.",
            "مرافق", "حارس",
            "Enter القائمة    Ctrl+Enter لعب    يمين/يسار تبويب",
            "Enter اختيار    Backspace رجوع",
            "يمين/يسار تعديل    Enter حفظ    Backspace رجوع",
            "Enter إجراءات    يمين/يسار تبويب",
            "أنت تلعب الآن بدور", "بدون ملابس تعمل فقط للشخصيات المكوّنة",

            "متر", "انظر إلى هذه الشخصية", "احذف هذه الشخصية", "احذف كل المحضرين", "تم حذف الشخصية.",

            "اللغة", "لون التمييز", "لون النص", "إظهار علامات الشخصيات", "حفظ الإعدادات", "تم الحفظ.",
            "مفعّل", "متوقف", "أحمر", "أخضر", "أزرق", "يمين/يسار تعديل، أعلى/أسفل قناة، Enter حفظ",

            "لا يُقتل", "أعطه كل الأسلحة", "شغّل حركة", "الحركات",
            "تكبير الكاميرا", "حركة الكاميرا", "ثابتة", "تمايل بطيء",
            "ميت", "(لا يُقتل الآن)", "(لم يعد لا يُقتل)", "(لديه أسلحة الآن)", "(يشغّل)",
            "بدون ملابس كمرافق", "بدون ملابس كحارس", "تعيين الصوت", "الصوت", "لون الخلفية",

            "الإحضار عند بدء اللعبة", "إعادة الألوان (أسود / أبيض)",
            "تمت إعادة الألوان إلى الأسود والأبيض.", "يمين/يسار لمعاينة الصوت",

            "محظور، فشل سابقاً", "تم بلوغ حد الإحضار", "تم التجاهل: شخصية غير آمنة",
            "النموذج غير مسجل", "إزالة الملابس (إن كان مدعوماً)"
        },
        // Russian
        {
            "Педы", "Заспавненные", "Настройки", "Обновить",

            "ПЕДЫ", "ДЕЙСТВИЯ", "Заспавнить рядом", "Заспавнить без одежды", "Играть за этого педа",
            "Сделать спутником", "Сделать телохранителем", "Отпустить", "Назад",

            "Поиск", "начните вводить", "Педы не установлены. Запустите PedLoader.Install.exe.",
            "Ничего не найдено", "Ещё никого не заспавнили", "Загрузка модели...", "Заспавнен",
            "Ошибка. Смотрите PedLoader.log", "Таймаут. Модель не зарегистрирована.",
            "теперь идёт за вами.", "теперь ваш телохранитель.", "отпущен.",
            "спутник", "охрана",
            "Enter меню    Ctrl+Enter играть    Влево/вправо вкладки",
            "Enter выбрать    Backspace назад",
            "Влево/вправо изменить    Enter сохранить    Backspace назад",
            "Enter действия    Влево/вправо вкладки",
            "Вы играете как", "Без одежды работает только для компонентных педов",

            "м", "Посмотреть на педа", "Удалить этого педа", "Удалить всех", "Пед удалён.",

            "Язык", "Цвет акцента", "Цвет текста", "Показывать метки педов", "Сохранить настройки", "Сохранено.",
            "Вкл", "Выкл", "Красный", "Зелёный", "Синий", "Влево/вправо значение, вверх/вниз канал, Enter сохранить",

            "Неуязвимый", "Дать всё оружие", "Проиграть анимацию", "АНИМАЦИИ",
            "Приближение", "Движение камеры", "Статично", "Медленное покачивание",
            "мёртв", "(теперь неуязвим)", "(больше не неуязвим)", "(получил оружие)", "(играет)",
            "Без одежды спутником", "Без одежды охраной", "Задать голос", "ГОЛОС", "Цвет фона",

            "Заспавнить при запуске", "Сбросить цвета (чёрный / белый)",
            "Цвета сброшены к чёрному и белому.", "Влево/вправо — прослушать голос",

            "Заблокировано, уже падало", "Достигнут лимит спавна", "Пропущено: небезопасный пед",
            "Модель не зарегистрирована", "Снять одежду (если поддерживается)"
        },
        // Spanish
        {
            "Peds", "Invocados", "Ajustes", "Actualizar",

            "PEDS", "ACCIONES", "Aparecer a mi lado", "Aparecer desnudo", "Jugar como este ped",
            "Hacer acompanante", "Hacer guardaespaldas", "Despedir", "Atras",

            "Buscar", "escribe para buscar", "No hay peds instalados. Ejecuta PedLoader.Install.exe.",
            "Sin resultados", "Aun no has invocado ninguno", "Cargando modelo...", "Aparecido",
            "Error. Revisa PedLoader.log", "Tiempo agotado. Modelo no registrado.",
            "ahora te sigue.", "ahora es tu guardaespaldas.", "despedido.",
            "acompanante", "guarda",
            "Enter menu    Ctrl+Enter jugar    Izq/Der pestanas",
            "Enter elegir    Backspace atras",
            "Izq/Der cambiar    Enter editar    Backspace atras",
            "Enter acciones    Izq/Der pestanas",
            "Ahora juegas como", "Desnudo solo afecta a peds por componentes",

            "m", "Mirar a este ped", "Eliminar este ped", "Eliminar todos", "Ped eliminado.",

            "Idioma", "Color de acento", "Color del texto", "Mostrar marcas de peds", "Guardar ajustes", "Guardado.",
            "Si", "No", "Rojo", "Verde", "Azul", "Izq/Der valor, Arriba/Abajo canal, Enter guardar",

            "Invencible", "Dar todas las armas", "Reproducir animacion", "ANIMACIONES",
            "Zoom de camara", "Movimiento de camara", "Fija", "Balanceo lento",
            "muerto", "(ahora invencible)", "(ya no invencible)", "(ahora tiene armas)", "(reproduciendo)",
            "Desnudo como acompanante", "Desnudo como guarda", "Elegir voz", "VOZ", "Color de fondo",

            "Aparecer al iniciar", "Restablecer colores (negro / blanco)",
            "Colores restablecidos a negro y blanco.", "Izq/Der escucha la voz",

            "Bloqueado, ya falló", "Límite de apariciones alcanzado", "Omitido: ped inseguro",
            "Modelo no registrado", "Quitar ropa (si es compatible)"
        },
        // German
        {
            "Peds", "Erzeugt", "Einstellungen", "Update",

            "PEDS", "AKTIONEN", "In der Nähe spawnen", "Ohne Kleidung spawnen", "Als dieses Ped spielen",
            "Begleiter (folgt dir)", "Leibwächter (schützt dich)", "Entlassen", "Zurück",

            "Suche", "zum Suchen tippen", "Keine Peds installiert. Starte PedLoader.Install.exe.",
            "Keine Treffer", "Noch nichts gespawnt", "Modell wird geladen...", "Gespawnt",
            "Fehler. Siehe PedLoader.log", "Zeitüberschreitung. Modell nicht registriert.",
            "folgt dir jetzt.", "ist jetzt dein Leibwächter.", "wurde entlassen.",
            "Begleiter", "Wache",
            "Enter Menü    Ctrl+Enter spielen    Links/Rechts Tabs",
            "Enter wählen    Backspace zurück",
            "Links/Rechts ändern    Enter bearbeiten    Backspace zurück",
            "Enter Aktionen    Links/Rechts Tabs",
            "Du spielst jetzt als", "Nackt gilt nur für Komponenten-Peds",

            "m entfernt", "Dieses Ped ansehen", "Dieses Ped löschen", "Alle gespawnten löschen", "Ped gelöscht.",

            "Sprache", "Akzentfarbe", "Textfarbe", "Ped-Hinweise anzeigen", "Einstellungen speichern", "Gespeichert.",
            "Ein", "Aus", "Rot", "Grün", "Blau", "Links/Rechts Wert, Hoch/Runter Kanal, Enter speichern",

            "Unbesiegbar", "Alle Waffen geben", "Animation abspielen", "ANIMATIONEN",
            "Kamerazoom", "Kamerabewegung", "Statisch", "Leichtes Wippen",
            "tot", "(jetzt unbesiegbar)", "(nicht mehr unbesiegbar)", "(hat jetzt Waffen)", "(spielt ab)",
            "Nackt als Begleiter", "Nackt als Wache", "Stimme festlegen", "STIMME", "Hintergrundfarbe",

            "Beim Start spawnen", "Farben zurücksetzen (schwarz / weiß)",
            "Farben auf Schwarz und Weiß zurückgesetzt.", "Links/Rechts hört die Stimme vor",

            "Blockiert, vorher fehlgeschlagen", "Spawn-Limit erreicht", "Übersprungen: unsicheres Ped",
            "Modell nicht registriert", "Kleidung entfernen (falls unterstützt)"
        },
        // Portuguese
        {
            "Peds", "Invocados", "Configurações", "Atualizar",

            "PEDS", "AÇÕES", "Invocar perto de mim", "Invocar sem roupas", "Jogar como este ped",
            "Tornar seguidor (acompanha)", "Tornar guarda (protege você)", "Dispensar", "Voltar",

            "Buscar", "digite para buscar", "Nenhum ped instalado. Execute PedLoader.Install.exe.",
            "Nenhum resultado", "Nenhum ped invocado ainda", "Carregando modelo...", "Invocado",
            "Falhou. Veja PedLoader.log", "Tempo esgotado. Modelo não registrado.",
            "agora segue você.", "agora é seu guarda.", "foi dispensado.",
            "seguidor", "guarda",
            "Enter menu    Ctrl+Enter jogar    Esq/Dir abas",
            "Enter selecionar    Backspace voltar",
            "Esq/Dir alterar    Enter editar    Backspace voltar",
            "Enter ações    Esq/Dir abas",
            "Você está jogando como", "Sem roupas afeta apenas peds por componentes",

            "m de distância", "Olhar para este ped", "Excluir este ped", "Excluir todos invocados", "Ped excluído.",

            "Idioma", "Cor de destaque", "Cor do texto", "Mostrar dicas dos peds", "Salvar configurações", "Salvo.",
            "Lig", "Desl", "Vermelho", "Verde", "Azul", "Esq/Dir ajustar, Cima/Baixo canal, Enter salvar",

            "Invencível", "Dar todas as armas", "Reproduzir animação", "ANIMAÇÕES",
            "Zoom da câmera", "Movimento da câmera", "Estática", "Balanço lento",
            "morto", "(agora invencível)", "(não é mais invencível)", "(agora tem armas)", "(reproduzindo)",
            "Sem roupas como seguidor", "Sem roupas como guarda", "Definir voz", "VOZ", "Cor de fundo",

            "Invocar ao iniciar", "Redefinir cores (preto / branco)",
            "Cores redefinidas para preto e branco.", "Esq/Dir ouve a voz",

            "Bloqueado, falhou antes", "Limite de invocação atingido", "Ignorado: ped inseguro",
            "Modelo não registrado", "Remover roupas (se suportado)"
        },
        // Chinese (Simplified)
        {
            "模型", "已生成", "设置", "更新",

            "模型", "操作", "在身边生成", "无衣物生成", "扮演此模型",
            "设为随从（跟随你）", "设为保镖（保护你）", "解散", "返回",

            "搜索", "输入以搜索", "未安装任何模型。请运行 PedLoader.Install.exe。",
            "无匹配结果", "尚未生成任何模型", "正在加载模型...", "已生成",
            "失败。请查看 PedLoader.log", "超时。模型未注册。",
            "现在跟随你。", "现在是你的保镖。", "已解散。",
            "随从", "保镖",
            "Enter 菜单    Ctrl+Enter 扮演    左/右 切换标签",
            "Enter 选择    Backspace 返回",
            "左/右 更改    Enter 编辑    Backspace 返回",
            "Enter 操作    左/右 切换标签",
            "你现在扮演的是", "无衣物仅影响部件组合模型",

            "米外", "看向此模型", "删除此模型", "删除全部已生成", "已删除模型。",

            "语言", "强调色", "文字颜色", "显示模型提示", "保存设置", "已保存。",
            "开", "关", "红", "绿", "蓝", "左/右 调整，上/下 通道，Enter 保存",

            "无敌", "给予全部武器", "播放动画", "动画",
            "镜头缩放", "镜头运动", "静止", "缓慢晃动",
            "已死亡", "（已无敌）", "（已取消无敌）", "（已获得武器）", "（播放中）",
            "无衣物生成为随从", "无衣物生成为保镖", "设置语音", "语音", "背景颜色",

            "启动时生成", "重置颜色（黑 / 白）",
            "颜色已重置为黑白色。", "左/右 试听语音",

            "已拦截，此前失败过", "已达到生成上限", "已跳过：不安全的模型",
            "模型未注册", "移除衣物（如支持）"
        }
    };

    const char* g_languageLabels[7] = { "English", "العربية", "Русский", "Español", "Deutsch", "Português", "中文" };

    // Quick presets so a colour can be picked without editing three channels.
    const unsigned g_presets[] =
    {
        0xFFFFFF, 0xFFC24A, 0xE85D5D, 0x64D08A, 0x5FB3F0, 0xC98CE8, 0xFF8A3D, 0x9E9E9E
    };
    const char* g_presetNames[] =
    {
        "White", "Amber", "Red", "Green", "Blue", "Violet", "Orange", "Grey"
    };

    Language g_language = Language::English;
    std::vector<std::string> g_cache;

    void Rebuild()
    {
        g_cache.clear();
        int index = static_cast<int>(g_language);
        for (int i = 0; i < static_cast<int>(Str::Count); i++)
        {
            g_cache.push_back(g_tables[index][i]);
        }
    }
}

namespace Localize
{
    Language ParseLanguage(const std::string& value)
    {
        if (value == "ar" || value == "arabic") return Language::Arabic;
        if (value == "ru" || value == "russian") return Language::Russian;
        if (value == "es" || value == "spanish") return Language::Spanish;
        if (value == "de" || value == "german" || value == "deutsch") return Language::German;
        if (value == "pt" || value == "portuguese" || value == "portugues") return Language::Portuguese;
        if (value == "zh" || value == "chinese" || value == "cn") return Language::Chinese;
        return Language::English;
    }

    const char* LanguageName(Language language)
    {
        switch (language)
        {
        case Language::Arabic: return "ar";
        case Language::Russian: return "ru";
        case Language::Spanish: return "es";
        case Language::German: return "de";
        case Language::Portuguese: return "pt";
        case Language::Chinese: return "zh";
        default: return "en";
        }
    }

    Language NextLanguage(Language language)
    {
        switch (language)
        {
        case Language::English: return Language::Arabic;
        case Language::Arabic: return Language::Russian;
        case Language::Russian: return Language::Spanish;
        case Language::Spanish: return Language::German;
        case Language::German: return Language::Portuguese;
        case Language::Portuguese: return Language::Chinese;
        default: return Language::English;
        }
    }

    const char* LanguageLabel(Language language)
    {
        int index = static_cast<int>(language);
        if (index < 0 || index >= 7) index = 0;
        return g_languageLabels[index];
    }

    void SetLanguage(Language language)
    {
        g_language = language;
        Rebuild();
    }

    Language CurrentLanguage() { return g_language; }

    bool IsRightToLeft() { return g_language == Language::Arabic; }

    const std::string& Get(Str id)
    {
        static const std::string empty;
        int index = static_cast<int>(id);
        if (index < 0 || index >= static_cast<int>(g_cache.size())) return empty;
        return g_cache[index];
    }

    const char* ColourName(int index)
    {
        if (index < 0 || index >= ColourPresetCount()) return g_presetNames[0];
        return g_presetNames[index];
    }

    int ColourPresetCount() { return static_cast<int>(sizeof(g_presets) / sizeof(g_presets[0])); }

    unsigned ColourPreset(int index)
    {
        if (index < 0 || index >= ColourPresetCount()) return 0xFFFFFF;
        return g_presets[index];
    }
}
