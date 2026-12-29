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
// The changes are those of pgl_changes for the same content, or none.
PGL_API pgl_status pgl_open(const wchar_t *path, const char *password, const unsigned char *changes, size_t changes_size, pgl_document **document);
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

typedef enum
{
    PGL_OTHER = 0, // shown but not edited: kinds without a tool here, and locked ones
    PGL_NOTE = 1,
    PGL_HIGHLIGHT = 2,
    PGL_UNDERLINE = 3,
    PGL_STRIKE_OUT = 4,
    PGL_PEN = 5,
    PGL_TEXT_BOX = 6,
    PGL_RECTANGLE = 7,
    PGL_ARROW = 8,
    PGL_SQUIGGLY = 9,
    PGL_FILLED_RECTANGLE = 10,
} pgl_annotation_kind;

// One line per visible annotation, the topmost last: "id kind color width x0 y0 x1 y1 lines (count x y x y ...)... author", 0x1E, text.
// The id stays the same until the document is closed, also through a save. Line breaks in the text are sent as 0x1F.
PGL_API pgl_status pgl_annotations(pgl_document *document, int page, char *buffer, size_t capacity, size_t *needed);

typedef struct
{
    int kind;
    int color; // 0xRRGGBB
    float width; // of the line, or the font size of a text box, in points
    int point_count;
} pgl_annotation;

// Changes belong between begin and end; what lies between is one step for undo. Ending without keep takes them back.
PGL_API pgl_status pgl_begin_edit(pgl_document *document, int first_page, int last_page);
PGL_API pgl_status pgl_end_edit(pgl_document *document, int keep);
// points: the top left corner of a note, the ends of an arrow, the line of a pen, two corners of each marked line or box.
PGL_API pgl_status pgl_add_annotation(pgl_document *document, int page, const pgl_annotation *values, const float *points, const char *text, const char *author);
// -1, 0 and NULL leave the colour, width, text and area as they are. Only notes, text boxes and rectangles have an area to set.
PGL_API pgl_status pgl_change_annotation(pgl_document *document, int page, int id, int color, float width, const char *text, const float *area);
PGL_API pgl_status pgl_move_annotation(pgl_document *document, int page, int id, float dx, float dy);
PGL_API pgl_status pgl_delete_annotation(pgl_document *document, int page, int id);
PGL_API pgl_status pgl_edit_state(pgl_document *document, int *can_undo, int *can_redo);
// The pages are those of the step taken back or done again, or -1 when there was none.
PGL_API pgl_status pgl_undo(pgl_document *document, int redo, int *first_page, int *last_page);

// Adds an entry under the top-level group in the contents tree, creating the group at the end if it is missing.
PGL_API pgl_status pgl_add_bookmark(pgl_document *document, const char *group, const char *title, int page, float y);
// One line per entry of the group: "id page y title". The page is -1 when it leads to none.
PGL_API pgl_status pgl_bookmarks(pgl_document *document, const char *group, char *buffer, size_t capacity, size_t *needed);
PGL_API pgl_status pgl_rename_bookmark(pgl_document *document, const char *group, int id, const char *title);
// The last one takes the group with it.
PGL_API pgl_status pgl_delete_bookmark(pgl_document *document, const char *group, int id);
// One line per entry, parents before their children: "level open page x y title". The page is -1 when it leads to none.
PGL_API pgl_status pgl_contents(pgl_document *document, char *buffer, size_t capacity, size_t *needed);

// Drops decoded pictures and parsed pages, which are read again when needed.
PGL_API pgl_status pgl_free_pictures(pgl_document *document);

// Saving. The changes are a PDF update: bytes that follow the original file. They include those the document was opened with,
// and none are new when there is nothing to undo. They stay valid until the next call. Not for a repaired document.
PGL_API pgl_status pgl_changes(pgl_document *document, const unsigned char **changes, size_t *size);
// The file as it was opened, also when it has been replaced or deleted since.
PGL_API pgl_status pgl_write_original(pgl_document *document, const char *path);
// Everything, written anew: the only way to save a repaired document.
PGL_API pgl_status pgl_rewrite(pgl_document *document, const char *path);
PGL_API pgl_status pgl_is_signed(pgl_document *document, int *is_signed);