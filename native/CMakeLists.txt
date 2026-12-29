cmake_minimum_required(VERSION 3.24)
project(pagelet_mupdf C)

# Passed by build.sh: the unpacked, checksum-verified MuPDF release.
set(MUPDF_DIR "" CACHE PATH "MuPDF source folder")
if(NOT EXISTS "${MUPDF_DIR}/Makelists")
  message(FATAL_ERROR "MUPDF_DIR does not point at a MuPDF source folder: '${MUPDF_DIR}'")
endif()

# Static C runtime, as Native AOT links it: mixing runtimes breaks the final link.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded")

# MuPDF's own makefile lists the third-party sources; reading them from there survives version bumps.
function(mupdf_sources variable out)
  file(STRINGS "${MUPDF_DIR}/Makelists" lines REGEX "^${variable} \\+= .*\\.c$")
  list(TRANSFORM lines REPLACE "^${variable} \\+= " "${MUPDF_DIR}/")
  if(NOT lines)
    message(FATAL_ERROR "No ${variable} in Makelists: the MuPDF layout changed")
  endif()
  set(${out} "${lines}" PARENT_SCOPE)
endfunction()

function(third_party name variable)
  mupdf_sources(${variable} sources)
  add_library(${name} OBJECT ${sources})
  # /w: third-party code, not ours to fix.
  target_compile_options(${name} PRIVATE /w /MP /O2 /Gy /Gw)
  target_compile_definitions(${name} PRIVATE NDEBUG WIN32 WIN64 _CRT_SECURE_NO_WARNINGS)
endfunction()

third_party(freetype FREETYPE_SRC)
target_include_directories(freetype PRIVATE "${MUPDF_DIR}/scripts/freetype" "${MUPDF_DIR}/thirdparty/freetype/include")
target_compile_definitions(freetype PRIVATE FT_CONFIG_MODULES_H="slimftmodules.h" FT_CONFIG_OPTIONS_H="slimftoptions.h" FT2_BUILD_LIBRARY)

third_party(jpeg LIBJPEG_SRC)
target_include_directories(jpeg PRIVATE "${MUPDF_DIR}/scripts/libjpeg" "${MUPDF_DIR}/thirdparty/libjpeg")

third_party(lcms2 LCMS2_SRC)
target_include_directories(lcms2 PRIVATE "${MUPDF_DIR}/thirdparty/lcms2/include")
target_compile_definitions(lcms2 PRIVATE HAVE_LCMS2MT=1 LCMS2MT_PREFIX=lcms2mt_)

third_party(zlib ZLIB_SRC)
target_include_directories(zlib PRIVATE "${MUPDF_DIR}/thirdparty/zlib")

third_party(jbig2dec JBIG2DEC_SRC)
target_include_directories(jbig2dec PRIVATE "${MUPDF_DIR}/thirdparty/jbig2dec" "${MUPDF_DIR}/include")
target_compile_definitions(jbig2dec PRIVATE HAVE_STDINT_H JBIG_EXTERNAL_MEMENTO_H="mupdf/memento.h")

third_party(openjpeg OPENJPEG_SRC)
target_include_directories(openjpeg PRIVATE "${MUPDF_DIR}/thirdparty/openjpeg/src/lib/openjp2")
target_compile_definitions(openjpeg PRIVATE OPJ_STATIC OPJ_HAVE_INTTYPES_H OPJ_HAVE_STDINT_H MUTEX_pthread=0)

file(GLOB core_sources "${MUPDF_DIR}/source/fitz/*.c" "${MUPDF_DIR}/source/pdf/*.c" "${MUPDF_DIR}/generated/resources/fonts/urw/*.c")
add_library(mupdf OBJECT ${core_sources})
target_compile_options(mupdf PRIVATE /w /MP /O2 /Gy /Gw)
target_include_directories(mupdf PUBLIC "${MUPDF_DIR}/include")
target_include_directories(mupdf PRIVATE
  "${MUPDF_DIR}/scripts/freetype" "${MUPDF_DIR}/thirdparty/freetype/include"
  "${MUPDF_DIR}/scripts/libjpeg" "${MUPDF_DIR}/thirdparty/libjpeg"
  "${MUPDF_DIR}/thirdparty/lcms2/include" "${MUPDF_DIR}/thirdparty/zlib"
  "${MUPDF_DIR}/thirdparty/jbig2dec" "${MUPDF_DIR}/thirdparty/openjpeg/src/lib/openjp2")
target_compile_definitions(mupdf
  PRIVATE NDEBUG WIN32 WIN64 _CRT_SECURE_NO_WARNINGS HAVE_LCMS2MT=1 LCMS2MT_PREFIX=lcms2mt_ OPJ_STATIC
  # PUBLIC: the wrapper must see the same configuration as the library it calls.
  PUBLIC
  FZ_ENABLE_JS=0          # PDFs must never run scripts
  FZ_ENABLE_XPS=0 FZ_ENABLE_SVG=0 FZ_ENABLE_CBZ=0 FZ_ENABLE_IMG=0 FZ_ENABLE_HTML=0 FZ_ENABLE_MD=0 FZ_ENABLE_FB2=0
  FZ_ENABLE_MOBI=0 FZ_ENABLE_EPUB=0 FZ_ENABLE_OFFICE=0 FZ_ENABLE_TXT=0 FZ_ENABLE_HTML_ENGINE=0
  FZ_ENABLE_OCR_OUTPUT=0 FZ_ENABLE_DOCX_OUTPUT=0 FZ_ENABLE_ODT_OUTPUT=0
  FZ_ENABLE_BARCODE=0 FZ_ENABLE_BROTLI=0 FZ_ENABLE_HYPHEN=0 FZ_ENABLE_HYPHEN_ALL=0
  TOFU TOFU_CJK)          # only the 14 standard PDF fonts are bundled; the rest come from Windows (system_fonts.c)

set(objects
  $<TARGET_OBJECTS:mupdf> $<TARGET_OBJECTS:freetype> $<TARGET_OBJECTS:jpeg> $<TARGET_OBJECTS:lcms2>
  $<TARGET_OBJECTS:zlib> $<TARGET_OBJECTS:jbig2dec> $<TARGET_OBJECTS:openjpeg>)
set(wrapper pagelet_mupdf.c annotations.c bookmarks.c saving.c page_render.c page_text.c file_stream.c system_fonts.c)

function(wrapper_options target)
  target_include_directories(${target} PRIVATE "${MUPDF_DIR}/include")
  target_compile_definitions(${target} PRIVATE $<TARGET_PROPERTY:mupdf,INTERFACE_COMPILE_DEFINITIONS> NDEBUG UNICODE _UNICODE)
  # MuPDF's headers are "external": /W4 /WX applies to our code only.
  target_compile_options(${target} PRIVATE /W4 /WX /external:anglebrackets /external:W0 /O2 /Gy /Gw)
endfunction()

# The published exe links this in.
add_library(pagelet_mupdf_static STATIC ${wrapper} ${objects})
wrapper_options(pagelet_mupdf_static)

# Debug runs and tests are JIT, which can only load a DLL.
add_library(pagelet_mupdf SHARED ${wrapper} ${objects})
wrapper_options(pagelet_mupdf)
target_compile_definitions(pagelet_mupdf PRIVATE PGL_DLL)
target_link_options(pagelet_mupdf PRIVATE /OPT:REF /OPT:ICF)

install(TARGETS pagelet_mupdf RUNTIME DESTINATION . ARCHIVE DESTINATION import)
install(TARGETS pagelet_mupdf_static ARCHIVE DESTINATION .)