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
} pgl_status;

// Bit flags of pgl_info.
enum
{
    PGL_REPAIRED = 1,         // damaged file: cannot be saved incrementally
    PGL_CAN_ANNOTATE = 2,     // the document's permissions allow annotations
    PGL_CAN_INCREMENTAL = 4,
};

typedef struct pgl_document pgl_document;

// A document and its MuPDF context. One thread at a time may use it; different documents are independent.
// Strings are UTF-8. Page coordinates are points from the top left of the unrotated page.
PGL_API pgl_status pgl_open(const wchar_t *path, const char *password, pgl_document **document);
PGL_API void pgl_close(pgl_document *document);
PGL_API const char *pgl_last_error(void);

PGL_API pgl_status pgl_info(pgl_document *document, int *page_count, int *flags);
PGL_API pgl_status pgl_page_size(pgl_document *document, int page, float *width, float *height);

// Draws the page's top left width x height pixels as 32bpp BGRX on white. rotation is in degrees, clockwise.
PGL_API pgl_status pgl_render(pgl_document *document, int page, float scale, int rotation, unsigned char *pixels, int width, int height);

// needed receives the size including the terminator; nothing is written when capacity is smaller.
PGL_API pgl_status pgl_page_text(pgl_document *document, int page, char *buffer, size_t capacity, size_t *needed);

PGL_API pgl_status pgl_add_note(pgl_document *document, int page, float x, float y, const char *text);
PGL_API pgl_status pgl_add_text_box(pgl_document *document, int page, float x0, float y0, float x1, float y1, const char *text);
PGL_API pgl_status pgl_add_arrow(pgl_document *document, int page, float x0, float y0, float x1, float y1);
PGL_API pgl_status pgl_add_highlight(pgl_document *document, int page, float x0, float y0, float x1, float y1);
PGL_API pgl_status pgl_annotation_count(pgl_document *document, int page, int *count);

// Adds an entry under the top-level group in the contents tree, creating the group at the end if it is missing.
PGL_API pgl_status pgl_add_bookmark(pgl_document *document, const char *group, const char *title, int page, float y);
// One line per entry, indented by a tab per level.
PGL_API pgl_status pgl_contents(pgl_document *document, char *buffer, size_t capacity, size_t *needed);

// Appends the changes to a file that must already be a byte-for-byte copy of the opened one.
PGL_API pgl_status pgl_append_changes(pgl_document *document, const char *copy_path);