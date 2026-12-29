#pragma once

#include <mupdf/fitz.h>
#include <mupdf/pdf.h>

#include "pagelet_mupdf.h"

typedef enum
{
    PGL_NO_PICTURES,
    PGL_PICTURES,
    PGL_SCAN,
} pgl_pictures;

// Enough for the pages on screen and the ones around them.
#define PGL_PARSED_PAGES 4

typedef struct
{
    fz_display_list *list; // NULL: free
    int page;
    pgl_pictures pictures;
} pgl_parsed_page;

struct pgl_document
{
    fz_context *ctx;
    pdf_document *pdf;
    fz_cookie cookie;      // of the render in progress; pgl_cancel_render sets its abort flag from another thread
    pgl_parsed_page parsed[PGL_PARSED_PAGES];
    int parsed_next;       // which one is replaced next
    fz_buffer *opened_with; // the changes that were given to pgl_open
    fz_buffer *changes;     // the answer of the last pgl_changes
};

pgl_status pgl_fail(const char *message);
pgl_status pgl_caught(fz_context *ctx);
// Must be called after changing a page, or it keeps rendering as it was.
void pgl_forget_pages(pgl_document *document);
// NULL when the page is not among the parsed ones.
const pgl_parsed_page *pgl_find_parsed(const pgl_document *document, int page);
// needed receives the size including the terminator; nothing is copied when capacity is smaller.
void pgl_copy_out(fz_context *ctx, fz_buffer *text, char *buffer, size_t capacity, size_t *needed);

void pgl_append_line(fz_context *ctx, fz_buffer *text, const char *line);

// Reads as if the added bytes, which must outlive the stream, stood at the end of the file.
fz_stream *pgl_open_shared_file(fz_context *ctx, const wchar_t *path, fz_buffer *added);
// Without the added bytes. Throws when the file has been written to since it was opened.
int64_t pgl_original_size(fz_context *ctx, fz_stream *stream);
void pgl_install_system_fonts(fz_context *ctx);