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
};

pgl_status pgl_fail(const char *message);
pgl_status pgl_caught(fz_context *ctx);
// Must be called after changing a page, or it keeps rendering as it was.
void pgl_forget_pages(pgl_document *document);

fz_stream *pgl_open_shared_file(fz_context *ctx, const wchar_t *path);
void pgl_install_system_fonts(fz_context *ctx);