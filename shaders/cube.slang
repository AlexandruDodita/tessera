struct Uniforms{
    float4x4 mvp;
    float4 offset;
};

[[vk::binding(0,1)]]
ConstantBuffer<Uniforms> cUniforms; 

struct VertexInput{

    [[vk::location(0)]]
    float3 positions;

    [[vk::location(1)]]
    float4 color; 
};

struct VertexOutput{
    float4 positions : SV_Position;

    float3 color : COLOR0;

    float3 worldPos : TEXCOORD0;
}


[shader("vertex")]
VertexOutput vertexMain(VertexInput input){
    VertexOutput output;

    input.positions = cUniforms.offset.xyz + input.positions;

    
    float4 worldPos = float4(input.positions, 1.0);
    output.positions = mul(cUniforms.mvp, worldPos);
    output.color = input.color.rgb;
    output.worldPos = input.positions;

    return output;
}

[shader("fragment")]
float4 fragmentMain(VertexOutput input) : SV_Target {
    float3 normalized = normalize(cross(ddy(input.worldPos), ddx(input.worldPos)));
    float3 toLight = normalize(float3(0.4f, 1.0f, 0.7f));

    float shade = 0.35 + 0.65 * saturate(dot(normalized, toLight));

    return float4(input.color*shade,1.0);
}
