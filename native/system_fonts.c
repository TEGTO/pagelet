#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "internal.h"
#include <mupdf/ucdn.h>

// Fonts every Windows 10/11 has or offers, best first. Serif and sans are not told apart: readable beats faithful here.
static const char *const chinese_simplified[] = { "msyh.ttc", "simsun.ttc", NULL };
static const char *const chinese_traditional[] = { "msjh.ttc", "mingliub.ttc", "msyh.ttc", NULL };
static const char *const japanese[] = { "YuGothM.ttc", "msgothic.ttc", "msyh.ttc", NULL };
static const char *const korean[] = { "malgun.ttf", "gulim.ttc", NULL };
static const char *const general[] = { "segoeui.ttf", "arial.ttf", NULL };
static const char *const indic[] = { "Nirmala.ttc", "Nirmala.ttf", NULL };
static const char *const thai[] = { "LeelawUI.ttf", "tahoma.ttf", NULL };
static const char *const symbols[] = { "seguisym.ttf", NULL };

static fz_font *load_first(fz_context *ctx, const char *const *names)
{
    wchar_t folder[MAX_PATH];
    char folder_utf8[MAX_PATH * 3];
    char path[MAX_PATH * 4];
    fz_font *font = NULL;

    UINT length = GetWindowsDirectoryW(folder, MAX_PATH);
    if (length == 0 || length >= MAX_PATH || !WideCharToMultiByte(CP_UTF8, 0, folder, -1, folder_utf8, sizeof folder_utf8, NULL, NULL))
        return NULL;

    for (; *names && !font; names++)
    {
        fz_snprintf(path, sizeof path, "%s/Fonts/%s", folder_utf8, *names);
        if (!fz_file_exists(ctx, path))
            continue;

        fz_try(ctx)
            font = fz_new_font_from_file(ctx, NULL, path, 0, 0);
        fz_catch(ctx)
            fz_report_error(ctx); // an unreadable font file is no reason to fail the page: try the next one
    }

    return font;
}

static fz_font *load_named(fz_context *ctx, const char *name, int bold, int italic, int needs_exact_metrics)
{
    (void)ctx, (void)name, (void)bold, (void)italic, (void)needs_exact_metrics;
    return NULL; // MuPDF then substitutes one of its bundled standard fonts
}

static fz_font *load_cjk(fz_context *ctx, const char *name, int ordering, int serif)
{
    (void)name, (void)serif;
    switch (ordering)
    {
    case FZ_ADOBE_CNS: return load_first(ctx, chinese_traditional);
    case FZ_ADOBE_JAPAN: return load_first(ctx, japanese);
    case FZ_ADOBE_KOREA: return load_first(ctx, korean);
    default: return load_first(ctx, chinese_simplified);
    }
}

static fz_font *load_fallback(fz_context *ctx, int script, int language, int serif, int bold, int italic)
{
    (void)serif, (void)bold, (void)italic;
    switch (script)
    {
    case UCDN_SCRIPT_HAN:
        if (language == FZ_LANG_ja) return load_first(ctx, japanese);
        if (language == FZ_LANG_ko) return load_first(ctx, korean);
        if (language == FZ_LANG_zh_Hant) return load_first(ctx, chinese_traditional);
        return load_first(ctx, chinese_simplified);
    case UCDN_SCRIPT_BOPOMOFO: return load_first(ctx, chinese_traditional);
    case UCDN_SCRIPT_HIRAGANA:
    case UCDN_SCRIPT_KATAKANA: return load_first(ctx, japanese);
    case UCDN_SCRIPT_HANGUL: return load_first(ctx, korean);
    case UCDN_SCRIPT_DEVANAGARI:
    case UCDN_SCRIPT_BENGALI:
    case UCDN_SCRIPT_GURMUKHI:
    case UCDN_SCRIPT_GUJARATI:
    case UCDN_SCRIPT_TAMIL:
    case UCDN_SCRIPT_TELUGU:
    case UCDN_SCRIPT_KANNADA:
    case UCDN_SCRIPT_MALAYALAM: return load_first(ctx, indic);
    case UCDN_SCRIPT_THAI: return load_first(ctx, thai);
    case UCDN_SCRIPT_COMMON:
    case UCDN_SCRIPT_INHERITED: return load_first(ctx, symbols);
    default: return load_first(ctx, general);
    }
}

void pgl_install_system_fonts(fz_context *ctx)
{
    fz_install_load_system_font_funcs(ctx, load_named, load_cjk, load_fallback);
}