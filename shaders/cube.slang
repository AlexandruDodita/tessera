struct Uniforms{
    float4x4 mvp;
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
}


[shader("vertex")]
VertexOutput vertexMain(VertexInput input){
    VertexOutput output;

    
    float4 worldPos = float4(input.positions, 1.0);
    output.positions = mul(cUniforms.mvp, worldPos);
    output.color = input.color.rgb;

    return output;
}

[shader("fragment")]
float4 fragmentMain(VertexOutput input) : SV_Target{
    return float4(input.color,1.0);
}
