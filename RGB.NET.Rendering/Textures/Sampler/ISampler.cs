namespace RGB.NET.Rendering;

/// <summary>
/// Represents a basic sampler combining the pixels of a region to a single pixel.
/// </summary>
/// <typeparam name="T">The type of the pixels.</typeparam>
public interface ISampler<T>
{
    /// <summary>
    /// Samples the pixels of the specified region to a single pixel.
    /// </summary>
    /// <param name="info">The region to sample. It contains at least one pixel.</param>
    /// <returns>The sampled pixel.</returns>
    T Sample(SamplerInfo<T> info);
}
