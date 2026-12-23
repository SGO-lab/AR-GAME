mergeInto(LibraryManager.library, {
    glClear: function (mask) {
        if (GLctx.getParameter(GLctx.FRAMEBUFFER_BINDING) === null && (mask & 0x00004000)) {
            var v = GLctx.getParameter(GLctx.COLOR_WRITEMASK);
            if (!v[0] && !v[1] && !v[2] && v[3]) {
                // Skip Unity's alpha-only opaque clear on the main WebGL canvas backbuffer
                return;
            }
        }
        GLctx.clear(mask);
    }
});
