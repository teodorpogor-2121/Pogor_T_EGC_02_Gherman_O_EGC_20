#version 330 core

// Iluminarea GOURAUD (sectiunea 5.1): lumina se calculeaza in VERTEX shader, o data pentru
// fiecare varf. Rasterizarea interpoleaza apoi CULOAREA rezultata intre cele trei varfuri.
// Toti vectorii sunt in WORLD SPACE (sectiunea 4.4).

layout (location = 0) in vec3 aPosition;
layout (location = 1) in vec3 aColor;
layout (location = 2) in vec2 aUV;
layout (location = 3) in vec3 aNormal;   // NOU: normala varfului, in object space

uniform mat4 uModel;          // object space -> world space (pozitiile)
uniform mat4 uView;
uniform mat4 uProjection;
uniform mat3 uNormalMatrix;   // NOU: object space -> world space (normalele), TODO 8.2
uniform vec4 uTint;           // culoarea obiectului

// Lumina si privitorul (uniformele cadrului, in world space)
uniform vec3 uLightPos;
uniform vec3 uLightColor;
uniform vec3 uViewPos;

// Materialul (parametri reglabili cu sagetile)
uniform float uKa;          // cat din culoare se vede si fara lumina directa (ambientala)
uniform float uKd;          // intensitatea componentei difuze
uniform float uKs;          // intensitatea reflexiei (speculara)
uniform float uShininess;   // exponentul reflexiei: mare = pata mica si "lucioasa"

out vec3 vColor;   // culoarea LUMINATA a varfului; se interpoleaza

void main()
{
    vec3 P = vec3(uModel * vec4(aPosition, 1.0));   // pozitia varfului in world space
    vec3 N = normalize(uNormalMatrix * aNormal);    // normala in world space, de lungime 1
    vec3 base = aColor * uTint.rgb;                 // culoarea proprie a suprafetei

    // [REZOLVAT] TODO 8.1: componenta ambientala si componenta difuza (Lambert)
    vec3 L = normalize(uLightPos - P);          // DE LA punct SPRE lumina
    float diffuse = max(dot(N, L), 0.0);
    vec3 color = uKa * base + uKd * diffuse * base * uLightColor;

    // [REZOLVAT] TODO 8.3: componenta speculara (Phong)
    if (diffuse > 0.0)                          // in umbra nu exista reflexie
    {
        vec3 V = normalize(uViewPos - P);       // spre camera
        vec3 R = reflect(-L, N);                // reflect primeste directia DINSPRE lumina
        float specular = pow(max(dot(R, V), 0.0), uShininess);
        color += uKs * specular * uLightColor;  // culoarea LUMINII, nu a obiectului
    }

    vColor = color;
    gl_Position = uProjection * uView * vec4(P, 1.0);
}