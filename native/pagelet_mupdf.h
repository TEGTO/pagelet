// The only MuPDF surface the app sees. MuPDF reports errors with longjmp, which must never cross managed frames, so
// every function here catches them and returns a pgl_status; pgl_last_error has the text.
#pragma once

#include <stddef.h>

#ifdef PGL_DLL
#define PGL_API __declspec(dllexport)
#else
#define PGL_API
#endif

typedef enum
{
    PGL_OK = 0,
    PGL_ERROR = 1,
    PGL_PASSWORD_NEEDED = 2,
    PGL_CANCELLED = 3,
} pgl_status;

// Bit flags of pgl_info.
enum
{
    PGL_REPAIRED = 1,         // damaged file: cannot be saved incrementally
    PGL_CAN_ANNOTATE = 2,     // the document's permissions allow annotations
    PGL_CAN_INCREMENTAL = 4,
    PGL_HAS_LABELS = 8,       // pages have names of their own, such as i, ii, iii
};

typedef struct pgl_document pgl_document;

// A document and its MuPDF context. One thread at a time may use it; different documents are independent.
// Strings are UTF-8. Page coordinates are points from the top left of the unrotated page.
PGL_API pgl_status pgl_open(const wchar_t *path, const char *password, pgl_document **document);
PGL_API void pgl_close(pgl_document *document);
PGL_API const char *pgl_last_error(void);

PGL_API pgl_status pgl_info(pgl_document *document, int *page_count, int *flags);
// sizes receives width and height in points for each page.
PGL_API pgl_status pgl_page_sizes(pgl_document *document, int first, int count, float *sizes);
PGL_API pgl_status pgl_page_label(pgl_document *document, int page, char *buffer, size_t capacity);

// A width x height piece of the page, x and y pixels from the top left of the scaled and rotated page.
typedef struct
{
    int page;
    float scale;  // pixels per point
    int rotation; // degrees, clockwise
    int dark;     // dark paper and light text; pictures keep their colours
    int x, y, width, height;
} pgl_view;

// Draws 32bpp BGRX, rows top down. Returns PGL_CANCELLED when pgl_cancel_render interrupted it.
PGL_API pgl_status pgl_render(pgl_document *document, const pgl_view *view, unsigned char *pixels);
// The one function another thread may call during a render. Stays in force, for later renders too, until called with 0:
// a render that cleared it by itself would miss a cancel arriving just before it starts.
PGL_API void pgl_cancel_render(pgl_document *document, int cancel);

// One character of a page. Each line ends with PGL_LINE_END and each block of lines with PGL_PARAGRAPH_END, without a box.
typedef struct
{
    int code; // Unicode
    float x0, y0, x1, y1;
} pgl_letter;

#define PGL_LINE_END 0x0A
#define PGL_PARAGRAPH_END 0x2029

// count receives how many there are; only as many as fit are written. Can be cancelled like a render.
PGL_API pgl_status pgl_page_letters(pgl_document *document, int page, pgl_letter *letters, int capacity, int *count);
// One line per link: "x0 y0 x1 y1 page x y address". The page is -1 for a link out of the document, which has an address.
// needed receives the size including the terminator; nothing is written when capacity is smaller.
PGL_API pgl_status pgl_page_links(pgl_document *document, int page, char *buffer, size_t capacity, size_t *needed);

PGL_API pgl_status pgl_add_note(pgl_document *document, int page, float x, float y, const char *text);
PGL_API pgl_status pgl_add_text_box(pgl_document *document, int page, float x0, float y0, float x1, float y1, const char *text);
PGL_API pgl_status pgl_add_arrow(pgl_document *document, int page, float x0, float y0, float x1, float y1);
PGL_API pgl_status pgl_add_highlight(pgl_document *document, int page, float x0, float y0, float x1, float y1);
PGL_API pgl_status pgl_annotation_count(pgl_document *document, int page, int *count);

// Adds an entry under the top-level group in the contents tree, creating the group at the end if it is missing.
PGL_API pgl_status pgl_add_bookmark(pgl_document *document, const char *group, const char *title, int page, float y);
// One line per entry, parents before their children: "level open page x y title". The page is -1 when it leads to none.
PGL_API pgl_status pgl_contents(pgl_document *document, char *buffer, size_t capacity, size_t *needed);

// Drops decoded pictures and parsed pages, which are read again when needed.
PGL_API pgl_status pgl_free_pictures(pgl_document *document);

// Appends the changes to a file that must already be a byte-for-byte copy of the opened one.
PGL_API pgl_status pgl_append_changes(pgl_document *document, const char *copy_path);