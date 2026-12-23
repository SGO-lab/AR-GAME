using System;
using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Abstraction over browser WebAR surface-tracking SDKs (e.g., Zappar Instant Tracking,
    /// Imagine WebAR World Tracker) so placement and gameplay stay SDK-agnostic.
    /// </summary>
    public interface IWebARSurfaceProvider
    {
        /// <summary>True once the camera/tracking session has started and is ready to report poses.</summary>
        bool IsSessionReady { get; }

        /// <summary>Raised when the AR tracking session finishes initializing.</summary>
        event Action SessionStarted;

        /// <summary>
        /// Starts the WebAR camera and surface tracker.
        /// Must be called from a user-tap gesture for iOS Safari permissions.
        /// </summary>
        void StartSession();

        /// <summary>
        /// Samples the current detected surface pose at the center reticle (or screen point).
        /// </summary>
        bool TryGetSurfacePose(out Pose pose);

        /// <summary>
        /// Anchors the game board root transform to the chosen surface pose.
        /// SDK adapters should parent or sync the transform with their world-anchor API here.
        /// </summary>
        void AnchorGameBoard(Transform boardRoot, Pose pose);

        /// <summary>
        /// Releases the current world anchor so the player can scan and place again.
        /// </summary>
        void ResetAnchor();
    }
}
