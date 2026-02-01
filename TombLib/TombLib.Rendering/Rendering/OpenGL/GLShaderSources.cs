namespace TombLib.Rendering.OpenGL
{
    /// <summary>
    /// Contains GLSL shader source code translated from the DirectX HLSL shaders.
    /// </summary>
    public static class GLShaderSources
    {
        public static string GetVertexShader(string shaderName)
        {
            return shaderName switch
            {
                "TextShader" => TextShaderVS,
                "SpriteShader" => SpriteShaderVS,
                "RoomShader" => RoomShaderVS,
                _ => throw new System.ArgumentException($"Unknown shader: {shaderName}")
            };
        }

        public static string GetFragmentShader(string shaderName)
        {
            return shaderName switch
            {
                "TextShader" => TextShaderPS,
                "SpriteShader" => SpriteShaderPS,
                "RoomShader" => RoomShaderPS,
                _ => throw new System.ArgumentException($"Unknown shader: {shaderName}")
            };
        }

        #region Text Shader

        public const string TextShaderVS = @"#version 330 core

layout(location = 0) in vec2 Position;
layout(location = 1) in uvec2 Uvw;

out vec3 vUvw;
flat out int vBlendMode;

void main()
{
    gl_Position = vec4(Position, 1.0, 1.0);
    
    // Decompress UV coordinates
    // Bit 0 - 24: U coordinate fixed point 0 - 1
    // Bit 24 - 48: V coordinate fixed point 0 - 1
    // Bit 48 - 60: W coordinate integer
    // Bit 61 - 64: Blend mode
    vUvw = vec3(
        float(Uvw.x & 0xffffffu) / 16777216.0,
        float((Uvw.x >> 24u) | ((Uvw.y & 0xffffu) << 8u)) / 16777216.0,
        float((Uvw.y >> 16u) & 0xfffu));
    vBlendMode = int(Uvw.y >> 28u);
}
";

        public const string TextShaderPS = @"#version 330 core

in vec3 vUvw;
flat in int vBlendMode;

uniform sampler2DArray FontTexture;

out vec4 FragColor;

void main()
{
    vec4 result;
    if (vBlendMode == 0)
    {
        result = texture(FontTexture, vUvw);
        result.a = (result.r + result.g + result.b) / 3.0;
        result.xyz *= result.a;
    }
    else
    {
        result = vec4(0.0, 0.0, 0.0, 0.6); // overlay
    }
    
    FragColor = result;
}
";

        #endregion

        #region Sprite Shader

        public const string SpriteShaderVS = @"#version 330 core

layout(location = 0) in vec3 Position;
layout(location = 1) in vec4 Color;
layout(location = 2) in uvec2 Uvw;

out vec4 vColor;
out vec3 vUvw;

void main()
{
    gl_Position = vec4(Position, 1.0);
    
    // Decompress UV coordinates
    vUvw = vec3(
        float(Uvw.x & 0xffffffu) / 16777216.0,
        float((Uvw.x >> 24u) | ((Uvw.y & 0xffffu) << 8u)) / 16777216.0,
        float((Uvw.y >> 16u) & 0xfffu));
    vColor = Color;
}
";

        public const string SpriteShaderPS = @"#version 330 core

in vec4 vColor;
in vec3 vUvw;

uniform sampler2DArray SpriteTexture;

out vec4 FragColor;

void main()
{
    vec4 result = texture(SpriteTexture, vUvw);
    result *= vColor * result.a;
    result.rgb *= result.a;
    
    if (result.a <= 0.05)
        discard;
    
    FragColor = result;
}
";

        #endregion

        #region Room Shader

        public const string RoomShaderVS = @"#version 330 core

layout(std140) uniform StateBuffer
{
    mat4 TransformMatrix;
    float RoomGridLineWidth;
    int RoomGridForce;
    int RoomDisableVertexColors;
    int ShowExtraBlendingModes;
    int ShowLightingWhiteTextureOnly;
    int LightMode;
};

layout(location = 0) in vec4 Position;
layout(location = 1) in vec4 Color;
layout(location = 2) in vec4 Overlay;
layout(location = 3) in uvec2 UvwAndBlendMode;
layout(location = 4) in uint EditorUv;

out vec4 vColor;
out vec4 vOverlay;
out vec3 vUvw;
flat out int vBlendMode;
out vec2 vEditorUv;
flat out int vEditorSectorTexture;

void main()
{
    vec4 pos = vec4(Position.xyz, 1.0);
    gl_Position = TransformMatrix * pos;
    
    vColor = RoomDisableVertexColors != 0 ? vec4(1.0, 1.0, 1.0, 1.0) : (Color * vec4(2.0, 2.0, 2.0, 1.0));
    
    if (LightMode == 1)
    {
        int r = int(vColor.r * 32.0);
        int g = int(vColor.g * 32.0);
        int b = int(vColor.b * 32.0);
        r = int(floor(float(r)));
        g = int(floor(float(g)));
        b = int(floor(float(b)));
        vColor = vec4(float(r) / 32.0, float(g) / 32.0, float(b) / 32.0, vColor.a);
    }
    else if (LightMode == 2)
    {
        float luma = (vColor.r * 0.2126) + (vColor.g * 0.7152) + (vColor.b * 0.0722);
        vColor = vec4(luma, luma, luma, vColor.a);
    }
    
    // Decompress UV coordinates
    vUvw = vec3(
        float(UvwAndBlendMode.x & 0xffffffu) / 16777216.0,
        float((UvwAndBlendMode.x >> 24u) | ((UvwAndBlendMode.y & 0xffffu) << 8u)) / 16777216.0,
        float((UvwAndBlendMode.y >> 16u) & 0xfffu));
    vBlendMode = int(UvwAndBlendMode.y >> 28u);
    
    // Sign extend the editor UV coordinates
    int editorUvX = int((EditorUv << 30u) >> 30u);
    int editorUvY = int(((EditorUv >> 2u) << 30u) >> 30u);
    // Manual sign extension for 2-bit values
    if ((EditorUv & 0x2u) != 0u) editorUvX |= int(0xFFFFFFFCu);
    if ((EditorUv & 0x8u) != 0u) editorUvY |= int(0xFFFFFFFCu);
    vEditorUv = vec2(float(editorUvX), float(editorUvY));
    
    vEditorSectorTexture = int(EditorUv);
    vOverlay = Overlay;
}
";

        public const string RoomShaderPS = @"#version 330 core

layout(std140) uniform StateBuffer
{
    mat4 TransformMatrix;
    float RoomGridLineWidth;
    int RoomGridForce;
    int RoomDisableVertexColors;
    int ShowExtraBlendingModes;
    int ShowLightingWhiteTextureOnly;
    int LightMode;
};

in vec4 vColor;
in vec4 vOverlay;
in vec3 vUvw;
flat in int vBlendMode;
in vec2 vEditorUv;
flat in int vEditorSectorTexture;

uniform sampler2DArray RoomTexture;
uniform sampler2DArray SectorTexture;

out vec4 FragColor;

float brightness(vec4 value)
{
    // ITU BT.601 perceived brightness formula
    return sqrt(pow(value.r, 2.0) * 0.299 + pow(value.g, 2.0) * 0.587 + pow(value.b, 2.0) * 0.114);
}

float ddAny(float value)
{
    return length(vec2(dFdx(value), dFdy(value)));
}

void main()
{
    int drawOutline = 0;
    vec4 result;
    
    if (vUvw.x != 0.0 && RoomGridForce == 0)
    {
        // Textured view
        result = texture(RoomTexture, vUvw);
        if (RoomDisableVertexColors == 0)
        {
            if (ShowLightingWhiteTextureOnly != 0)
            {
                result = vec4(1.0, 1.0, 1.0, 1.0);
            }
        }
        
        vec3 colorAdd = max(vColor.xyz - 1.0, 0.0) * 0.37;
        vec3 colorMul = min(vColor.xyz, vec3(1.0));
        result.xyz = result.xyz * colorMul + colorAdd;
        result.w *= vColor.w;
        
        result.xyz *= vColor.w; // Turn into premultiplied alpha
        result.xyz *= result.w;
        
        if (vBlendMode >= 2) // Alpha-blended modes
        {
            if (ShowExtraBlendingModes != 0 && vBlendMode != 2)
            {
                // Checkerboard pattern
                vec2 sineUV = sin(vEditorUv * 8.0 * 3.14);
                vec2 distUV = fwidth(sineUV);
                vec2 smoothUV = smoothstep(-distUV, distUV, sineUV);
                smoothUV = 2.0 * smoothUV - 1.0;
                float cbColor = 0.5 * smoothUV.x * smoothUV.y + 0.5;
                
                if (vBlendMode == 5) // Subtractive
                {
                    result.xyz *= 1.0 - cbColor * 0.5;
                    result.w = cbColor * 0.8;
                }
                else if (vBlendMode == 8) // Exclusive
                {
                    result.xyz = abs(cbColor - result.xyz);
                    result.w = (1.0 - cbColor) * 0.5;
                }
                else if (vBlendMode == 9) // Screen
                {
                    result.xyz *= 1.0 - cbColor * 0.3;
                    result.w = cbColor * 0.8;
                }
                else if (vBlendMode == 10) // Lighten
                {
                    result.xyz *= 1.0 - cbColor * 0.2;
                    result.w = cbColor * 0.5;
                }
            }
            else
            {
                result.w = 0.0;
            }
        }
    }
    else
    {
        // Geometric view
        drawOutline = 1;
        
        if (vUvw.y == 0.0 && RoomGridForce == 0)
        {
            result = vec4(0.0, 0.0, 0.0, 0.0);
        }
        else
        {
            if ((vEditorSectorTexture & 0x40) != 0) // Overlay or native color?
            {
                result = vOverlay;
            }
            else
            {
                result = vec4(
                    float((vEditorSectorTexture >> 8) & 0xff) * (1.0 / 255.0),
                    float((vEditorSectorTexture >> 16) & 0xff) * (1.0 / 255.0),
                    float((vEditorSectorTexture >> 24) & 0xff) * (1.0 / 255.0),
                    1.0);
            }
            
            if ((vEditorSectorTexture & 0x20) != 0) // Dim?
            {
                result.xyz *= 0.70;
            }
            
            // Apply texture on top, if exists
            if ((vEditorSectorTexture & 0x40) != 0)
            {
                vec4 texColor = texture(SectorTexture, vec3(vEditorUv, float(vEditorSectorTexture >> 8)));
                if (brightness(result) > 0.8)
                    result.xyz = clamp(result.xyz - texColor.xyz, 0.0, 1.0);
                else
                    result.xyz = clamp(result.xyz + texColor.xyz, 0.0, 1.0);
            }
        }
    }
    
    if ((vEditorSectorTexture & 0x80) != 0 && RoomGridForce == 0) // Selected and textured?
    {
        result.xyz = clamp(result.xyz + (vOverlay.xyz * 0.1) * result.w, 0.0, 1.0);
        drawOutline = 2;
    }
    
    if ((vEditorSectorTexture & 0x10) != 0) // Highlight?
    {
        result.xyz = clamp(result.xyz + 0.2, 0.0, 1.0);
    }
    
    if (drawOutline > 0)
    {
        // Draw outline
        vec2 absUV = abs(vEditorUv);
        
        float lineWidth = (RoomGridLineWidth * 1024.0) / gl_FragCoord.w - 0.5;
        float resolutionX = ddAny(vEditorUv.x);
        float resolutionY = ddAny(vEditorUv.y);
        float resolutionDiagonal = ddAny(vEditorUv.x + vEditorUv.y);
        
        float distanceX = min(absUV.x, 1.0 - absUV.x);
        float distanceY = min(absUV.y, 1.0 - absUV.y);
        float distanceDiagonal = min(
            abs(vEditorUv.x + vEditorUv.y + 1.0),
            abs(vEditorUv.x + vEditorUv.y));
        
        float lineX = distanceX / resolutionX - lineWidth;
        float lineY = distanceY / resolutionY - lineWidth;
        float lineDiagonal = distanceDiagonal / resolutionDiagonal - lineWidth;
        
        float sectorAreaStrength = clamp(min(min(lineX, lineY), lineDiagonal), 0.0, 1.0);
        
        result.xyz *= sectorAreaStrength;
        if (drawOutline == 2)
            result.xyz -= (sectorAreaStrength - 1.0) * vOverlay.xyz;
        
        result.w = 1.0 - (1.0 - result.w) * sectorAreaStrength;
    }
    
    // Use overlay's alpha as global alpha for any mode (needed for hidden rooms)
    result *= vOverlay.w;
    
    if ((result.x + result.y + result.z + result.w) < 0.02)
        discard;
    
    FragColor = result;
}
";

        #endregion
    }
}
